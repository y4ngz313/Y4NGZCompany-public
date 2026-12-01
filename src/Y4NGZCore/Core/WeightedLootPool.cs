using System;
using System.Collections.Generic;
using System.Globalization;

namespace Y4NGZCompany.Core
{
    public readonly struct WeightedLootEntry
    {
        public readonly string Name;
        public readonly int Weight;
        public readonly int Count;

        public WeightedLootEntry(string name, int weight, int count)
        {
            Name = name;
            Weight = weight;
            Count = count;
        }
    }

    public static class WeightedLootPool
    {
        public static List<WeightedLootEntry> Parse(string configuredItems, Action<string> rejected = null)
        {
            var entries = new List<WeightedLootEntry>();
            if (string.IsNullOrWhiteSpace(configuredItems))
                return entries;

            string[] rawEntries = configuredItems.Split(';');
            for (int i = 0; i < rawEntries.Length; i++)
            {
                string rawEntry = rawEntries[i].Trim();
                if (rawEntry.Length == 0)
                    continue;

                string[] fields = rawEntry.Split('|');
                if (fields.Length != 3
                    || string.IsNullOrWhiteSpace(fields[0])
                    || !int.TryParse(fields[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int weight)
                    || weight <= 0
                    || !int.TryParse(fields[2].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int count)
                    || count <= 0)
                {
                    rejected?.Invoke(rawEntry);
                    continue;
                }

                entries.Add(new WeightedLootEntry(fields[0].Trim(), weight, count));
            }

            return entries;
        }

        public static int PickIndex(IReadOnlyList<WeightedLootEntry> entries, double unitRoll)
        {
            if (entries == null || entries.Count == 0)
                return -1;

            long totalWeight = 0;
            for (int i = 0; i < entries.Count; i++)
                totalWeight += entries[i].Weight;

            if (totalWeight <= 0)
                return -1;

            double roll = unitRoll * totalWeight;
            long cursor = 0;
            for (int i = 0; i < entries.Count; i++)
            {
                cursor += entries[i].Weight;
                if (roll < cursor)
                    return i;
            }

            return entries.Count - 1;
        }
    }
}
