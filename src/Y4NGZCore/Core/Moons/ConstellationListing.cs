using System;
using System.Collections.Generic;

namespace Y4NGZCore.Moons
{
    /// <summary>
    /// One constellation from LethalConstellations' <c>ManualSetupListing</c> cfg lines: its lookup
    /// key, its name as written, and its moon names in file order.
    /// </summary>
    internal sealed class ConstellationListing
    {
        internal string Key;
        internal string DisplayName;
        internal List<string> Moons;

        /// <summary>
        /// Every constellation in <paramref name="cfgLines"/>, in file order, one per key: the
        /// listings of <see cref="ParseManualSetupSegments"/>, where a listing whose key equals an
        /// earlier one, ignoring case, replaces that listing in its position.
        /// </summary>
        internal static List<ConstellationListing> ParseManualSetupListing(IEnumerable<string> cfgLines, Func<string, string> normalizeKey)
        {
            var listings = new List<ConstellationListing>();
            var positions = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (ConstellationListing listing in ParseManualSetupSegments(cfgLines, normalizeKey))
            {
                if (positions.TryGetValue(listing.Key, out int position))
                {
                    listings[position] = listing;
                }
                else
                {
                    positions.Add(listing.Key, listings.Count);
                    listings.Add(listing);
                }
            }

            return listings;
        }

        /// <summary>
        /// One listing per segment of <paramref name="cfgLines"/>, in file order, a repeated name
        /// included. A line counts when, trimmed, it starts with <c>ManualSetupListing</c> (any
        /// case) and has an <c>=</c>; its value holds <c>Name: Moon, Moon; Name: Moon</c> segments,
        /// each name and moon trimmed. A segment without a colon, a name or a moon is skipped.
        /// <paramref name="normalizeKey"/> turns a name into its <see cref="Key"/>.
        /// </summary>
        internal static List<ConstellationListing> ParseManualSetupSegments(IEnumerable<string> cfgLines, Func<string, string> normalizeKey)
        {
            var listings = new List<ConstellationListing>();
            foreach (string rawLine in cfgLines)
            {
                string line = rawLine.Trim();
                if (!line.StartsWith("ManualSetupListing", StringComparison.OrdinalIgnoreCase))
                    continue;

                int equals = line.IndexOf('=');
                if (equals < 0)
                    continue;

                string value = line.Substring(equals + 1).Trim();
                foreach (string segment in value.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    int colon = segment.IndexOf(':');
                    if (colon < 0)
                        continue;

                    string constellation = segment.Substring(0, colon).Trim();
                    var moons = new List<string>();
                    foreach (string rawMoon in segment.Substring(colon + 1).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        string moon = rawMoon.Trim();
                        if (!string.IsNullOrWhiteSpace(moon))
                            moons.Add(moon);
                    }

                    if (string.IsNullOrWhiteSpace(constellation) || moons.Count == 0)
                        continue;

                    listings.Add(new ConstellationListing { Key = normalizeKey(constellation), DisplayName = constellation, Moons = moons });
                }
            }

            return listings;
        }
    }
}
