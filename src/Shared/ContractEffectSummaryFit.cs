using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Y4NGZCompany.Contracts._Shared
{
    /// <summary>
    /// Fits a reward or penalty summary into a width. Linked privately into Contracted, Ship Systems and the
    /// tests; it reads the shared text only, never an effect.
    /// </summary>
    internal static class ContractEffectSummaryFit
    {
        private const string Separator = ", ";
        private const string More = " MORE";

        /// <summary>
        /// Every item joined with ", " when that fits in <paramref name="maxLength"/>; else the longest leading
        /// run that fits followed by ", +N MORE" (N = the items left out); else "+N MORE" alone (N = every item).
        /// Empty for no items.
        /// </summary>
        internal static string Fit(IReadOnlyList<string> items, int maxLength)
        {
            int count = items.Count;
            if (count == 0)
                return string.Empty;

            int length = -Separator.Length;
            for (int i = 0; i < count; i++)
                length += Separator.Length + items[i].Length;
            if (length <= maxLength)
                return Join(items, count, 0, length);

            for (int take = count - 1; take >= 1; take--)
            {
                length -= Separator.Length + items[take].Length;
                int rest = count - take;
                int fitted = length + Separator.Length + 1 + Digits(rest) + More.Length;
                if (fitted <= maxLength)
                    return Join(items, take, rest, fitted);
            }

            return "+" + count.ToString(CultureInfo.InvariantCulture) + More;
        }

        /// <summary>
        /// A built summary (<see cref="Fit"/>'s output, or a foreign host's) cut to <paramref name="width"/> that
        /// never shows a number the reward lacks and never drops one. Empty for a null, blank or unusable
        /// summary. In order: the summary as is when it fits; the longest run of leading whole items plus a count
        /// of the rest (", +n MORE" when <paramref name="more"/>, else " +n"; a trailing ", +K MORE" counts K
        /// items); the first item cut to the room the count leaves; the first item cut to the whole width with
        /// no count; "+N MORE" when that fits; else empty.
        /// </summary>
        internal static string Shorten(string summary, int width, bool more)
        {
            if (string.IsNullOrWhiteSpace(summary))
                return string.Empty;
            if (summary.Length <= width)
                return summary;

            string[] parts = summary.Split(new[] { Separator }, StringSplitOptions.None);
            int count = parts.Length;
            int hidden = 0;
            string last = parts[count - 1];
            if (last.Length > 1 + More.Length && last[0] == '+' && last.EndsWith(More, StringComparison.Ordinal)
                && int.TryParse(last.AsSpan(1, last.Length - 1 - More.Length), NumberStyles.None,
                    CultureInfo.InvariantCulture, out int marker)
                && marker <= int.MaxValue - (count - 1))
            {
                hidden = marker;
                count--;
            }
            if (count == 0)
                return string.Empty;

            int length = -Separator.Length;
            for (int i = 0; i < count; i++)
                length += Separator.Length + parts[i].Length;
            for (int take = count; take >= 1; take--)
            {
                if (take < count)
                    length -= Separator.Length + parts[take].Length;
                string tail = Tail(count - take + hidden, more);
                if (length + tail.Length <= width)
                    return Join(parts, take) + tail;
            }

            string tailAfterFirst = Tail(count - 1 + hidden, more);
            string cut = Cut(parts[0], width - tailAfterFirst.Length);
            if (cut != null)
                return cut + tailAfterFirst;
            if (tailAfterFirst.Length > 0 && (cut = Cut(parts[0], width)) != null)
                return cut;

            string total = "+" + (count + hidden).ToString(CultureInfo.InvariantCulture) + More;
            return total.Length <= width ? total : string.Empty;
        }

        private static string Tail(int rest, bool more)
        {
            if (rest <= 0)
                return string.Empty;
            string number = rest.ToString(CultureInfo.InvariantCulture);
            return more ? Separator + "+" + number + More : " +" + number;
        }

        /// <summary>
        /// One item in <paramref name="room"/> characters, or null. A word holding a digit is a number: it is never
        /// cut or dropped. Order: as is; the text after the first ": " when the label before it holds no digit;
        /// trailing words without a digit removed one at a time (the first word stays); a cut inside the last
        /// word ending in "." when every removed character is a non-digit.
        /// </summary>
        private static string Cut(string item, int room)
        {
            if (room < 1)
                return null;
            if (item.Length <= room)
                return item;

            int label = item.IndexOf(": ", StringComparison.Ordinal);
            if (label > 0 && label + 2 < item.Length && !HasDigit(item, 0, label))
            {
                item = item.Substring(label + 2);
                if (item.Length <= room)
                    return item;
            }

            int end = item.Length;
            while (end > room)
            {
                int space = item.LastIndexOf(' ', end - 1);
                if (space <= 0 || HasDigit(item, space + 1, end))
                    break;
                end = space;
            }
            if (end <= room)
                return item.Substring(0, end);

            if (room < 2 || HasDigit(item, room - 1, end))
                return null;
            string head = item.Substring(0, room - 1).TrimEnd();
            return head.Length == 0 ? null : head + ".";
        }

        private static bool HasDigit(string text, int start, int end)
        {
            for (int i = start; i < end; i++)
            {
                if (char.IsDigit(text[i]))
                    return true;
            }
            return false;
        }

        private static string Join(IReadOnlyList<string> items, int take, int rest, int length)
        {
            var text = new StringBuilder(length);
            for (int i = 0; i < take; i++)
            {
                if (i > 0)
                    text.Append(Separator);
                text.Append(items[i]);
            }
            if (rest > 0)
                text.Append(Separator).Append('+').Append(rest.ToString(CultureInfo.InvariantCulture)).Append(More);
            return text.ToString();
        }

        private static string Join(string[] items, int take) => string.Join(Separator, items, 0, take);

        private static int Digits(int value)
        {
            int digits = 1;
            while (value >= 10)
            {
                value /= 10;
                digits++;
            }
            return digits;
        }
    }
}
