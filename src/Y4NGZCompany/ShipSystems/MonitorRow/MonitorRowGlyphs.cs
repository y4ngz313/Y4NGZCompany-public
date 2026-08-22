using System;
using System.Collections.Generic;
using UnityEngine;

namespace Y4NGZCompany.ShipSystems.MonitorRow
{
    internal enum MonitorRowGlyph
    {
        Moon,
        Fuel,
        Contract,
        Shop,
        Upgrade,
        Credits,
        Warning,
        Escalation,
        Crew,
        Clock,
        Battery
    }

    /// <summary>Point-filtered one-bit glyphs; colour is supplied by the card palette.</summary>
    internal static class MonitorRowGlyphs
    {
        private static readonly Dictionary<string, Texture2D> Cache = new Dictionary<string, Texture2D>();

        internal static Texture2D Get(MonitorRowGlyph glyph, string variant = null)
        {
            string key = glyph + ":" + (variant ?? string.Empty);
            if (Cache.TryGetValue(key, out Texture2D cached) && cached != null)
                return cached;

            Texture2D texture = Build(glyph, variant);
            Cache[key] = texture;
            return texture;
        }

        internal static void DestroyAll()
        {
            foreach (Texture2D texture in Cache.Values)
            {
                if (texture != null) UnityEngine.Object.Destroy(texture);
            }
            Cache.Clear();
        }

        private static Texture2D Build(MonitorRowGlyph glyph, string variant)
        {
            const int size = 16;
            Color32[] pixels = new Color32[size * size];
            Color32 on = new Color32(255, 255, 255, 255);
            int seed = StableHash(glyph + ":" + (variant ?? string.Empty));

            for (int y = 1; y < size - 1; y++)
            {
                for (int x = 1; x < size - 1; x++)
                {
                    bool lit = IsGlyphPixel(glyph, x, y, seed);
                    pixels[y * size + x] = lit ? on : default;
                }
            }

            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false)
            {
                name = "LGUShipSystems_MonitorRowGlyph_" + glyph + "_" + Math.Abs(seed),
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            texture.SetPixels32(pixels);
            texture.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            return texture;
        }

        private static bool IsGlyphPixel(MonitorRowGlyph glyph, int x, int y, int seed)
        {
            int dx = x - 8;
            int dy = y - 8;
            switch (glyph)
            {
                case MonitorRowGlyph.Moon:
                    return dx * dx + dy * dy <= 37 && ((x + y + seed) & 3) != 0;
                case MonitorRowGlyph.Fuel:
                    return y >= 3 && y <= 13 && Math.Abs(dx) <= (y < 9 ? (y - 2) / 2 : (14 - y));
                case MonitorRowGlyph.Contract:
                    return (x == 3 || x == 12 || y == 3 || y == 12) && x >= 3 && x <= 12 && y >= 3 && y <= 12 ||
                           (x == y && x >= 6 && x <= 10);
                case MonitorRowGlyph.Shop:
                    return y == 5 && x >= 3 && x <= 12 || y >= 6 && y <= 12 && (x == 4 || x == 11 || y == 12);
                case MonitorRowGlyph.Upgrade:
                    return Math.Abs(dx) <= 1 || (y <= 7 && Math.Abs(dx) <= 7 - y) || (y >= 11 && x >= 4 && x <= 12);
                case MonitorRowGlyph.Credits:
                    return (x == 5 || x == 10 || y == 3 || y == 8 || y == 13) && x >= 4 && x <= 11;
                case MonitorRowGlyph.Warning:
                    return y >= 2 && y <= 13 && Math.Abs(dx) <= (y - 1) / 2 && (y == 13 || Math.Abs(dx) == (y - 1) / 2 || (x == 8 && y >= 6));
                case MonitorRowGlyph.Escalation:
                    return (y == 12 && x >= 2 && x <= 13) || (x == 4 && y >= 8) || (x == 8 && y >= 5) || (x == 12 && y >= 2);
                case MonitorRowGlyph.Crew:
                    return dx * dx + (dy + 3) * (dy + 3) <= 9 || (y >= 9 && Math.Abs(dx) <= y - 8);
                case MonitorRowGlyph.Clock:
                    return dx * dx + dy * dy >= 30 && dx * dx + dy * dy <= 45 || x == 8 && y >= 4 && y <= 8 || y == 8 && x >= 8 && x <= 11;
                case MonitorRowGlyph.Battery:
                    return x >= 3 && x <= 12 && y >= 4 && y <= 12 && (x == 3 || x == 12 || y == 4 || y == 12 || x <= 6) ||
                           (x >= 7 && x <= 9 && y == 2);
                default:
                    return ((x * 13 + y * 7 + seed) & 7) == 0;
            }
        }

        private static int StableHash(string value)
        {
            unchecked
            {
                int hash = 17;
                for (int i = 0; i < value.Length; i++) hash = hash * 31 + value[i];
                return hash;
            }
        }
    }
}
