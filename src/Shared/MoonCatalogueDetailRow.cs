using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Y4NGZCompany.TerminalCompatibility
{
    /// <summary>
    /// Linked into each owner, with no runtime dependency between Contracted and ShipSystems.
    /// Only the two explicitly owned fields are rewritten. The catalogue's moon row and
    /// foreign detail rows (LMU sale/orbit tags, weather, dividers) remain byte-for-byte intact.
    /// </summary>
    internal static class MoonCatalogueDetailRow
    {
        private static readonly Regex OwnedRow = new Regex(
            @"^  (?=<color=)(?:(?<contract><color=#00D7E6>Contract: [^<>\r\n]+</color>)(?: \| )?)?(?<fuel><color=#EFB939>Fuel: [^<>\r\n]+</color>)?\r?$",
            RegexOptions.CultureInvariant);

        internal static bool HasDetails(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            foreach (string line in text.Split('\n'))
                if (OwnedRow.IsMatch(line)) return true;
            return false;
        }

        internal static bool TryRead(string line, out string contractField, out string fuelField)
        {
            Match match = OwnedRow.Match(line);
            contractField = match.Groups["contract"].Value;
            fuelField = match.Groups["fuel"].Value;
            return match.Success;
        }

        internal static string Field(string value, bool contract)
        {
            string safe = value?.Replace("<", "").Replace(">", "").Replace("\r", " ").Replace("\n", " ");
            return string.IsNullOrWhiteSpace(safe) ? string.Empty
                : contract ? "<color=#00D7E6>Contract: " + safe + "</color>"
                : "<color=#EFB939>Fuel: " + safe + "</color>";
        }

        internal static string Join(string contractField, string fuelField)
            => contractField + (contractField.Length > 0 && fuelField.Length > 0 ? " | " : "") + fuelField;

        internal static string Annotate(string text, Func<string, string> resolve, bool contract)
        {
            if (string.IsNullOrEmpty(text)) return text;
            string[] lines = text.Split('\n');
            var result = new List<string>(lines.Length);
            for (int i = 0; i < lines.Length; i++)
            {
                string row = lines[i];
                result.Add(row);
                string value = resolve(row);
                Match previous = i + 1 < lines.Length ? OwnedRow.Match(lines[i + 1]) : Match.Empty;
                if (value == null && !previous.Success) continue;

                string contractField = previous.Success ? previous.Groups["contract"].Value : string.Empty;
                string fuelField = previous.Success ? previous.Groups["fuel"].Value : string.Empty;
                if (previous.Success) i++;
                // Values come from contract names and numeric fuel quotes, never rich text.
                string field = Field(value, contract);
                if (contract) contractField = field;
                else fuelField = field;
                string detail = Join(contractField, fuelField);
                if (detail.Length > 0)
                    result.Add("  " + detail + (row.EndsWith("\r", StringComparison.Ordinal) ? "\r" : ""));
            }
            return string.Join("\n", result);
        }
    }
}
