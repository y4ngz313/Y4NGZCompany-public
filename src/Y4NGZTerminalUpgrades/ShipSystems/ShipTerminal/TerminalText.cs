using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

namespace Y4NGZCompany.ShipSystems.ShipTerminal
{
    internal static class TerminalText
    {
        internal const int MenuWidth = 78;
        internal const int DetailWidth = 68;

        internal static string Header(string title)
        {
            string clean = string.IsNullOrWhiteSpace(title) ? "TERMINAL" : title.Trim().ToUpperInvariant();
            // The rules are chrome; only the title earns white.
            return TerminalPalette.ChromeText("============= ")
                + TerminalPalette.WhiteText(clean)
                + TerminalPalette.ChromeText(" =============");
        }

        internal static string Row(string text, bool selected, bool enabled, bool accent = false, bool greyed = false, bool whiteSelectable = false)
        {
            string marker = selected && enabled ? "> " : "  ";
            string value = marker + (text ?? string.Empty);
            if (greyed)
                return TerminalPalette.GreyText(value);
            if (!enabled)
                return TerminalPalette.WhiteText(value);
            if (whiteSelectable)
                return TerminalPalette.WhiteText(value);
            return TerminalPalette.AccentText(value);
        }

        internal static string FormatColumns(params Tuple<string, int, string>[] columns)
        {
            var builder = new StringBuilder();
            for (int i = 0; i < columns.Length; i++)
            {
                string text = Trim(columns[i].Item1 ?? string.Empty, Math.Max(1, columns[i].Item2));
                builder.Append(text.PadRight(columns[i].Item2));
                if (i < columns.Length - 1)
                    builder.Append("  ");
            }
            return builder.ToString();
        }

        internal static IEnumerable<string> Wrap(string text, int width)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                yield return "No survey notes are available.";
                yield break;
            }

            string normalized = text.Replace("\r", string.Empty);
            foreach (string paragraph in normalized.Split('\n'))
            {
                string remaining = SquashWhitespace(paragraph);
                if (remaining.Length == 0)
                {
                    yield return string.Empty;
                    continue;
                }

                while (remaining.Length > width)
                {
                    int split = remaining.LastIndexOf(' ', width);
                    if (split <= 0)
                        split = width;

                    yield return remaining.Substring(0, split).TrimEnd();
                    remaining = remaining.Substring(split).TrimStart();
                }

                if (remaining.Length > 0)
                    yield return remaining;
            }
        }

        internal static string SquashWhitespace(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return string.Empty;

            return string.Join(" ", value.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries));
        }

        internal static string Trim(string value, int width)
        {
            if (string.IsNullOrEmpty(value))
                return string.Empty;
            return value.Length <= width ? value : value.Substring(0, Mathf.Max(0, width - 1)) + ".";
        }

        internal static string NormalizeKey(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return string.Empty;

            return new string(value
                .ToLowerInvariant()
                .Where(ch => char.IsLetterOrDigit(ch) || ch == '/')
                .ToArray());
        }
    }
}
