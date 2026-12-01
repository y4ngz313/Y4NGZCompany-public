using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Y4NGZCompany.TerminalCompatibility
{
    /// <summary>
    /// Linked privately into both annotators. Layout is based on rendered content and TMP
    /// measurements, not plugin presence, row index, or a fixed number of character columns.
    /// Only our fields/gaps are movable; unfamiliar columns retain their own row layout.
    /// </summary>
    internal static class MoonCatalogueColumns
    {
        private const string GapLink = "y4ngz.catalogue-gap";
        private static readonly Regex Gap = new Regex(
            @" ?<link=""y4ngz.catalogue-gap""><space=[0-9.]+></link>", RegexOptions.CultureInvariant);
        private static readonly Regex Contract = new Regex(
            @"<color=#00D7E6>\[(?<value>[^<>\r\n\]]+)\]</color>", RegexOptions.CultureInvariant);
        private static readonly Regex RawFuel = new Regex(
            @"<color=#FF5220>FUEL (?<value>[^<>\r\n]+)</color>", RegexOptions.CultureInvariant);
        private static readonly Regex RenderedFuel = new Regex(
            @"(?<owned><link=""y4ngz.catalogue-fuel"">)?<pos=100%><space=-[0-9.]+><color=#EFB939>(?<icon><sprite name=""ship_fuel"" tint=1>|FUEL)(?<value>[^<>\r\n]+)</color>(?(owned)</link>)",
            RegexOptions.CultureInvariant);
        private static readonly Regex Tags = new Regex(@"<[^>]*>", RegexOptions.CultureInvariant);
        private static readonly Regex MoonRow = new Regex(@"^(?:\s|<[^>]*>)*\*", RegexOptions.CultureInvariant);
        private static readonly Regex ForeignLayout = new Regex(
            @"<(?:pos|space|indent|line-indent|width|align|margin|size|mspace|cspace|sprite|link|font|b|i|voffset|rotate|nobr|style)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex Weather = new Regex(@"^(?:(?:\([^()\r\n]+\)|\[planetTime\])\s*)*$", RegexOptions.CultureInvariant);

        internal static string RemoveLayout(string text) => string.IsNullOrEmpty(text) ? text : Gap.Replace(text, " ");

        internal static string RestoreFuel(string text) => string.IsNullOrEmpty(text) ? text
            : RenderedFuel.Replace(text, m => "<color=#FF5220>FUEL " + m.Groups["value"].Value + "</color>");

        internal static string RemoveFuel(string line) => RemoveMatches(RemoveMatches(line, RenderedFuel), RawFuel);

        internal static bool RequiresDetails(string text, Func<string, int> nameEnd)
        {
            // A layout/font/link tag can open above the rows and affect the whole page.
            // Remove our own fuel positioning before looking for foreign layout ownership.
            if (ForeignLayout.IsMatch(RemoveFuel(text))) return true;
            foreach (string line in text.Split('\n'))
            {
                int end = nameEnd(line);
                if (end < 0) continue;
                // Fuel is allowed to own a right-edge position. Foreign positional tags,
                // price/risk columns, sale labels, etc. remain on their untouched base row.
                string tail = RemoveMatches(RemoveFuel(line.Substring(end)), Contract);
                if (!IsWeather(tail)) return true;
            }
            return false;
        }

        internal static string RenderFuel(string text, string icon, Func<string, float> measure)
        {
            return RawFuel.Replace(text, m =>
            {
                string cost = icon + m.Groups["value"].Value;
                float width = measure(cost) + 2f;
                if (!Finite(width) || width <= 0f) return m.Value;
                return "<link=\"y4ngz.catalogue-fuel\"><pos=100%><space=-"
                    + Number(width) + "><color=#EFB939>" + cost + "</color></link>";
            });
        }

        // Fixed-width custom terminal cells cannot use RenderFuel's whole-page <pos=100%>.
        // The caller trims the digits with TerminalText.Trim; a sprite occupies one cell.
        internal static string FixedFuelCell(string digits, string icon, int width)
        {
            int contentWidth = digits.Length + (icon.Length > 0 ? 1 : 0);
            return new string(' ', Math.Max(0, width - contentWidth)) + icon + digits;
        }

        internal static string Arrange(string text, float availableWidth, Func<string, float> measure)
        {
            if (string.IsNullOrEmpty(text) || measure == null || !Finite(availableWidth) || availableWidth <= 0f)
                return text;
            text = RemoveLayout(text);
            if (MoonCatalogueDetailRow.HasDetails(text)) return text;
            string[] lines = text.Split('\n');
            var rows = new List<Row>();
            float nameWidth = 0f, contractWidth = 0f;
            float spaceWidth = measure(" ");
            float gap = Math.Max(1f, Math.Max(spaceWidth, measure("MM") - measure("M"))) * 2f;
            if (!Finite(gap)) return PromoteToDetails(text);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (!MoonRow.IsMatch(line)) continue;
                Match contract = Contract.Match(line), fuel = FuelMatch(line);
                if (!contract.Success && !fuel.Success) continue;
                string withoutFuel = RemoveFuel(line).TrimEnd('\r');
                contract = Contract.Match(withoutFuel);
                var row = new Row { Index = i, Base = withoutFuel, Fuel = fuel,
                    Ending = line.EndsWith("\r", StringComparison.Ordinal) ? "\r" : "" };
                if (contract.Success)
                {
                    row.Name = withoutFuel.Substring(0, contract.Index).TrimEnd();
                    row.Contract = contract.Value;
                    row.Weather = TrimVisibleStart(withoutFuel.Substring(contract.Index + contract.Length));
                    row.HasWeather = Tags.Replace(row.Weather, "").Trim().Length > 0;
                    if (!IsWeather(row.Weather) || ForeignLayout.IsMatch(row.Name)) return PromoteToDetails(text);
                    nameWidth = Math.Max(nameWidth, measure(row.Name));
                    contractWidth = Math.Max(contractWidth, measure(row.Contract));
                }
                rows.Add(row);
            }
            float contractStart = nameWidth + gap, weatherStart = contractStart + contractWidth + gap;
            foreach (Row row in rows)
            {
                string fuelContent = row.Fuel.Success && row.Fuel.Groups["icon"].Success
                    ? row.Fuel.Groups["icon"].Value + row.Fuel.Groups["value"].Value : row.Fuel.Value;
                float fuelWidth = row.Fuel.Success ? measure(fuelContent) + 2f : 0f;
                float end = row.Contract == null ? measure(row.Base)
                    : row.HasWeather ? weatherStart + measure(row.Weather) : contractStart + measure(row.Contract);
                if (!Finite(end) || !Finite(fuelWidth) || end > availableWidth - (row.Fuel.Success ? fuelWidth + gap : 0f))
                    return PromoteToDetails(text);
            }
            foreach (Row row in rows)
            {
                string value = row.Base;
                if (row.Contract != null)
                {
                    value = row.Name + Padding(contractStart - measure(row.Name), spaceWidth) + row.Contract;
                    if (row.HasWeather)
                        value += Padding(weatherStart - contractStart - measure(row.Contract), spaceWidth);
                    value += row.Weather;
                }
                if (row.Fuel.Success)
                    value += " " + row.Fuel.Value;
                lines[row.Index] = value + row.Ending;
            }
            return string.Join("\n", lines);
        }

        /// <summary>Move only our inline fields below crowded/foreign rows, preserving any existing detail fields.</summary>
        internal static string PromoteToDetails(string text)
        {
            string[] lines = RemoveLayout(text).Split('\n');
            var result = new List<string>(lines.Length);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (!MoonRow.IsMatch(line)) { result.Add(line); continue; }
                Match contract = Contract.Match(line), fuel = FuelMatch(line);
                if (!contract.Success && !fuel.Success) { result.Add(line); continue; }
                string baseRow = RemoveMatches(RemoveFuel(line), Contract);
                string contractField = "", fuelField = "";
                if (i + 1 < lines.Length && MoonCatalogueDetailRow.TryRead(lines[i + 1], out contractField, out fuelField)) i++;
                if (contract.Success) contractField = MoonCatalogueDetailRow.Field(contract.Groups["value"].Value, true);
                if (fuel.Success) fuelField = MoonCatalogueDetailRow.Field(fuel.Groups["value"].Value, false);
                result.Add(baseRow);
                result.Add("  " + MoonCatalogueDetailRow.Join(contractField, fuelField)
                    + (baseRow.EndsWith("\r", StringComparison.Ordinal) ? "\r" : ""));
            }
            return string.Join("\n", result);
        }

        private static Match FuelMatch(string line)
        {
            Match rendered = RenderedFuel.Match(line);
            return rendered.Success ? rendered : RawFuel.Match(line);
        }
        private static bool IsWeather(string text) => Weather.IsMatch(Tags.Replace(text, "").Trim());
        // Keep a literal separator after the name for mods that parse the returned string.
        // The remaining advance is marked so only our spacing is replaced on the next pass.
        private static string Padding(float width, float spaceWidth) => " <link=\"" + GapLink + "\"><space="
            + Number(Math.Max(0f, width - spaceWidth)) + "></link>";
        private static string Number(float value) => value.ToString("0.###", CultureInfo.InvariantCulture);
        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private static string RemoveMatches(string line, Regex pattern)
        {
            MatchCollection matches = pattern.Matches(line);
            for (int i = matches.Count - 1; i >= 0; i--)
            {
                int start = matches[i].Index, length = matches[i].Length;
                if (start > 0 && line[start - 1] == ' ') { start--; length++; }
                line = line.Remove(start, length);
            }
            return line;
        }
        private static string TrimVisibleStart(string text)
        {
            // Keep closing color/link tags from a decorated name, while discarding only
            // leading visible spaces. They must still close before the weather is drawn.
            string tags = "";
            int at = 0;
            while (at < text.Length)
            {
                if (char.IsWhiteSpace(text[at])) { at++; continue; }
                if (text[at] != '<') break;
                int end = text.IndexOf('>', at);
                if (end < 0) break;
                tags += text.Substring(at, end - at + 1); at = end + 1;
            }
            return tags + text.Substring(at);
        }
        private sealed class Row
        {
            internal int Index;
            internal string Base, Name, Contract, Weather, Ending;
            internal bool HasWeather;
            internal Match Fuel;
        }
    }
}
