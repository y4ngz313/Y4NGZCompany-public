using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Y4NGZCompany.ShipSystems.MonitorRow
{
    /// <summary>
    /// A tile plus how badly the page wants to keep it. Walls differ in how
    /// many screens the row has, so every page declares more tiles than the
    /// narrowest supported row and sheds the least important ones.
    /// </summary>
    internal readonly struct MonitorRowPageTile
    {
        internal MonitorRowPageTile(MonitorRowTile tile, int priority)
        {
            Tile = tile;
            Priority = priority;
        }

        internal MonitorRowTile Tile { get; }
        internal int Priority { get; }
    }

    internal static class MonitorRowPageBuilder
    {
        internal static MonitorRowTile Tile(
            string label,
            string value,
            MonitorRowGlyph glyph,
            string variant = null,
            MonitorRowCardSemantic semantic = MonitorRowCardSemantic.Normal)
        {
            return new MonitorRowTile
            {
                Label = label ?? string.Empty,
                Value = value ?? string.Empty,
                Icon = MonitorRowGlyphs.Get(glyph, variant),
                Semantic = semantic
            };
        }

        internal static MonitorRowTile Plain(
            string label,
            string value,
            MonitorRowCardSemantic semantic = MonitorRowCardSemantic.Normal)
        {
            return new MonitorRowTile
            {
                Label = label ?? string.Empty,
                Value = value ?? string.Empty,
                Semantic = semantic
            };
        }

        /// <summary>
        /// Fits the declared tiles to the physical row, dropping the least
        /// important first and preserving reading order for the rest.
        /// </summary>
        internal static MonitorRowCard Compose(
            string key,
            MonitorRowCardSemantic semantic,
            MonitorRowPageLayout layout,
            List<MonitorRowPageTile> tiles)
        {
            int capacity = Mathf.Max(1, layout != null ? layout.FaceCount : 1);
            while (tiles.Count > capacity)
                tiles.RemoveAt(FindLeastImportant(tiles));

            MonitorRowTile[] ordered = new MonitorRowTile[tiles.Count];
            for (int i = 0; i < tiles.Count; i++)
                ordered[i] = tiles[i].Tile;
            return MonitorRowCard.Create(key, semantic, layout, ordered);
        }

        private static int FindLeastImportant(List<MonitorRowPageTile> tiles)
        {
            int worst = 0;
            for (int i = 1; i < tiles.Count; i++)
            {
                if (tiles[i].Priority >= tiles[worst].Priority)
                    worst = i;
            }
            return worst;
        }

        /// <summary>
        /// Breaks a sentence into per-screen fragments on word boundaries. This
        /// is the only case where one message spans the row, and splitting on
        /// words is what keeps a bezel from landing inside a word.
        /// </summary>
        internal static string[] SplitAcross(string text, int count)
        {
            count = Mathf.Max(1, count);
            string[] chunks = new string[count];
            for (int i = 0; i < count; i++)
                chunks[i] = string.Empty;
            if (string.IsNullOrWhiteSpace(text))
                return chunks;

            string[] words = text.Trim().Split(
                new[] { ' ', '\t', '\r', '\n' },
                StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0)
                return chunks;

            StringBuilder[] builders = new StringBuilder[count];
            for (int i = 0; i < count; i++)
                builders[i] = new StringBuilder();

            // Balance by character length so no single screen ends up with the
            // whole sentence while its neighbours sit empty.
            int totalLength = 0;
            for (int i = 0; i < words.Length; i++)
                totalLength += words[i].Length + 1;
            int budget = Mathf.Max(1, totalLength / count);

            int slot = 0;
            for (int i = 0; i < words.Length; i++)
            {
                int remainingWords = words.Length - i;
                int remainingSlots = count - slot;
                if (slot < count - 1 &&
                    builders[slot].Length > 0 &&
                    builders[slot].Length + words[i].Length + 1 > budget &&
                    remainingWords >= remainingSlots)
                {
                    slot++;
                }
                if (builders[slot].Length > 0)
                    builders[slot].Append(' ');
                builders[slot].Append(words[i]);
            }

            for (int i = 0; i < count; i++)
                chunks[i] = builders[i].ToString();
            return chunks;
        }
    }
}
