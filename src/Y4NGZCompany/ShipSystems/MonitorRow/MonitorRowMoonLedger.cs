using System;
using System.Collections.Generic;

namespace Y4NGZCompany.ShipSystems.MonitorRow
{
    /// <summary>
    /// The set of moons a save has landed on, as a value that survives a round
    /// trip through one ES3 string. Distinct moons rather than total landings,
    /// so a second trip to the same moon does not move the number.
    ///
    /// Unity-free so the counting rule is testable without a game: the whole
    /// point of the number is that it is right across a reload, and that is not
    /// something an in-game pass can check quickly.
    /// </summary>
    internal static class MonitorRowMoonLedger
    {
        private const char Separator = ';';

        internal static HashSet<string> Parse(string raw)
        {
            HashSet<string> ledger = new HashSet<string>(StringComparer.Ordinal);
            if (string.IsNullOrEmpty(raw))
                return ledger;

            string[] parts = raw.Split(new[] { Separator }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
            {
                string id = parts[i].Trim();
                if (id.Length > 0)
                    ledger.Add(id);
            }
            return ledger;
        }

        /// <summary>
        /// Sorted, so a save file's contents do not churn between writes purely
        /// because a HashSet enumerated in a different order.
        /// </summary>
        internal static string Serialize(HashSet<string> ledger)
        {
            if (ledger == null || ledger.Count == 0)
                return string.Empty;

            List<string> ordered = new List<string>(ledger);
            ordered.Sort(StringComparer.Ordinal);
            return string.Join(Separator.ToString(), ordered.ToArray());
        }

        /// <summary>
        /// Returns true only when this moon had not been visited before, which
        /// is what makes a repeat landing free rather than a double count.
        /// </summary>
        internal static bool Record(HashSet<string> ledger, string moonId)
        {
            if (ledger == null || string.IsNullOrEmpty(moonId))
                return false;
            return ledger.Add(moonId);
        }

        /// <summary>
        /// A moon's stable identity. The planet name is preferred over the level
        /// id because a modded moon's id can move between sessions as other mods
        /// are added or removed, and an id that moves would count one moon
        /// twice. The id is the fallback for a moon with no name at all.
        ///
        /// The separator is stripped so no name can split one entry into two.
        /// </summary>
        internal static string MoonId(int levelId, string planetName)
        {
            string name = (planetName ?? string.Empty).Replace(Separator, ' ').Trim();
            if (name.Length > 0)
                return name.ToUpperInvariant();
            return "#" + levelId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        internal static int Count(HashSet<string> ledger)
        {
            return ledger == null ? 0 : ledger.Count;
        }
    }
}
