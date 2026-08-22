using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZCompany.Contracts._Shared
{
    /// <summary>
    /// #556: the ledger row is drawn over an opaque scrub mask, so none of the vanilla CRT
    /// art behind it survives. Two vanilla surfaces therefore have to be reproduced by the
    /// row itself, or the bottom strip reads as a clean hole punched in a grimy panel:
    /// the scanline wash across the report, and the distressed (grainy, broken) rules the
    /// vanilla player boxes are outlined with.
    ///
    /// Both prefer the real vanilla asset and fall back to a procedural one. Everything here
    /// is built at most once per process and cached in a static; nothing runs per frame, and
    /// no vanilla asset is ever mutated - the vanilla sprite is referenced, never edited.
    /// </summary>
    internal static class PerformanceReportSurfaceSprites
    {
        private const int ScanlinePeriodPixels = 4;
        private const int DistressStripLengthPixels = 64;
        private const int DistressStripThicknessPixels = 2;
        // Fixed so the grain is the same every round and every session. A grain that
        // re-rolls per report reads as flicker rather than as wear.
        private const int DistressSeed = 0x554E;

        private static bool _primed;
        private static Sprite _vanillaScanlineSprite;
        private static Sprite _vanillaBoxFrameSprite;
        private static Sprite _proceduralScanlineSprite;
        private static Sprite _horizontalDistressSprite;
        private static Sprite _verticalDistressSprite;

        /// <summary>
        /// The 9-sliced sprite the vanilla report outlines its player boxes with, or null
        /// when nothing usable was found. Null is the normal, supported case: the caller
        /// falls back to <see cref="GetDistressSprite"/> on plain border rules.
        /// </summary>
        internal static Sprite VanillaBoxFrameSprite => _vanillaBoxFrameSprite;

        /// <summary>
        /// Looks once for the vanilla art this row wants to match. Safe to call every report;
        /// the search only runs until it has been given a real hierarchy to search.
        /// </summary>
        internal static void PrimeFromVanilla(Transform reportRoot)
        {
            if (_primed || reportRoot == null)
                return;

            _primed = true;
            // Neutralized on the way in. The vanilla art is authored red and we tint it with
            // whatever hue the active theme carries; multiplying an arbitrary hue into red art
            // gives mud. The vanilla sprite itself is only read - never modified.
            _vanillaScanlineSprite = Neutralize(FindVanillaScanlineSprite(reportRoot));
            _vanillaBoxFrameSprite = Neutralize(FindVanillaBoxFrameSprite(reportRoot));
            ContractsBootstrap.Log?.LogInfo(
                "[MoonContracts.ReportDiag] Report surface sprite sourcing: " +
                $"scanline={DescribeSprite(_vanillaScanlineSprite)} (fallback=procedural {ScanlinePeriodPixels}px period), " +
                $"boxFrame={DescribeSprite(_vanillaBoxFrameSprite)} (fallback=procedural seeded grain).");
        }

        /// <summary>The tile for the row-wide CRT wash: vanilla's if we found it, ours if not.</summary>
        internal static Sprite GetScanlineSprite()
        {
            if (_vanillaScanlineSprite != null)
                return _vanillaScanlineSprite;

            if (_proceduralScanlineSprite == null)
                _proceduralScanlineSprite = CreateProceduralScanlineSprite();
            return _proceduralScanlineSprite;
        }

        /// <summary>
        /// A tileable strip of seeded alpha/thickness jitter, used to break up a border rule
        /// so it wears like the vanilla box outlines instead of reading as a clean 2px line.
        /// </summary>
        internal static Sprite GetDistressSprite(bool horizontal)
        {
            if (horizontal)
            {
                if (_horizontalDistressSprite == null)
                    _horizontalDistressSprite = CreateDistressSprite(true);
                return _horizontalDistressSprite;
            }

            if (_verticalDistressSprite == null)
                _verticalDistressSprite = CreateDistressSprite(false);
            return _verticalDistressSprite;
        }

        /// <summary>
        /// Falls back to the source sprite when the neutral copy cannot be made - a sprite on
        /// a compressed or non-blittable texture. A slightly wrong hue beats no surface.
        /// </summary>
        private static Sprite Neutralize(Sprite source)
        {
            if (source == null)
                return null;

            return PerformanceReportThemeMeshEffect.GetNeutralCopy(source) ?? source;
        }

        private static Sprite FindVanillaScanlineSprite(Transform reportRoot)
        {
            Graphic[] graphics = reportRoot.GetComponentsInChildren<Graphic>(true);
            for (int i = 0; i < graphics.Length; i++)
            {
                Graphic graphic = graphics[i];
                if (graphic == null || IsModOwned(graphic.transform))
                    continue;

                if (graphic is Image image
                    && image.sprite != null
                    && ContainsIgnoreCase(image.sprite.name, "scanline"))
                {
                    return image.sprite;
                }

                // The CRT wash is just as likely to be an unsprited RawImage, in which case
                // its texture is what tiles - wrap it in a sprite of our own rather than
                // touching the RawImage.
                if (graphic is RawImage raw
                    && raw.texture is Texture2D texture
                    && (ContainsIgnoreCase(texture.name, "scanline") || ContainsIgnoreCase(raw.name, "scanline")))
                {
                    return TryWrapTexture(texture);
                }
            }

            return null;
        }

        /// <summary>
        /// The vanilla player boxes live under "BGBoxes". Only a sprite authored with a
        /// 9-slice border can be stretched over a cell without smearing its grain, so a
        /// borderless sprite is rejected rather than used badly.
        /// </summary>
        private static Sprite FindVanillaBoxFrameSprite(Transform reportRoot)
        {
            Transform boxes = FindDescendantByName(reportRoot, "BGBoxes") ?? reportRoot;
            Image[] images = boxes.GetComponentsInChildren<Image>(true);
            for (int i = 0; i < images.Length; i++)
            {
                Image image = images[i];
                if (image == null || image.sprite == null || IsModOwned(image.transform))
                    continue;

                Sprite sprite = image.sprite;
                if (sprite.border == Vector4.zero)
                    continue;
                if (sprite.rect.width < 4f || sprite.rect.height < 4f)
                    continue;

                return sprite;
            }

            return null;
        }

        private static Sprite CreateProceduralScanlineSprite()
        {
            var texture = new Texture2D(1, ScanlinePeriodPixels, TextureFormat.RGBA32, false)
            {
                name = "Y4NGZ_ReportScanlineTile",
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Repeat,
            };

            var pixels = new Color32[ScanlinePeriodPixels];
            for (int y = 0; y < ScanlinePeriodPixels; y++)
            {
                // One lit row per period. The Image's own alpha decides how subtle the wash
                // is; the tile itself stays a clean on/off mask so it survives any tint.
                byte alpha = y == 0 ? (byte)255 : (byte)0;
                pixels[y] = new Color32(255, 255, 255, alpha);
            }

            texture.SetPixels32(pixels);
            texture.Apply(false, false);
            return CreateTileSprite(texture, "Y4NGZ_ReportScanline");
        }

        private static Sprite CreateDistressSprite(bool horizontal)
        {
            int length = DistressStripLengthPixels;
            int thickness = DistressStripThicknessPixels;
            int width = horizontal ? length : thickness;
            int height = horizontal ? thickness : length;

            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = horizontal ? "Y4NGZ_ReportDistressH" : "Y4NGZ_ReportDistressV",
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Repeat,
            };

            // Seeded per axis so the horizontal and vertical rules do not wear identically,
            // but identically every run - the grain is wear, not noise.
            var random = new System.Random(horizontal ? DistressSeed : DistressSeed + 977);
            var pixels = new Color32[width * height];
            for (int step = 0; step < length; step++)
            {
                byte opacity = PickDistressOpacity(random);
                // Thickness jitter: the outer edge of the rule drops out here and there, which
                // is what makes the line look eaten rather than merely faded.
                bool eatOuterEdge = random.NextDouble() < 0.22;
                for (int across = 0; across < thickness; across++)
                {
                    byte alpha = eatOuterEdge && across == thickness - 1 ? (byte)0 : opacity;
                    int x = horizontal ? step : across;
                    int y = horizontal ? across : step;
                    pixels[y * width + x] = new Color32(255, 255, 255, alpha);
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(false, false);
            return CreateTileSprite(texture, texture.name);
        }

        private static byte PickDistressOpacity(System.Random random)
        {
            double roll = random.NextDouble();
            if (roll < 0.05)
                return 0;
            if (roll < 0.18)
                return 115;
            if (roll < 0.38)
                return 190;
            return 255;
        }

        private static Sprite TryWrapTexture(Texture2D texture)
        {
            try
            {
                return Sprite.Create(
                    texture,
                    new Rect(0f, 0f, texture.width, texture.height),
                    new Vector2(0.5f, 0.5f),
                    100f,
                    0,
                    SpriteMeshType.FullRect);
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static Sprite CreateTileSprite(Texture2D texture, string name)
        {
            Sprite sprite = Sprite.Create(
                texture,
                new Rect(0f, 0f, texture.width, texture.height),
                new Vector2(0.5f, 0.5f),
                100f,
                0,
                SpriteMeshType.FullRect);
            sprite.name = name;
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }

        private static Transform FindDescendantByName(Transform root, string name)
        {
            if (root == null)
                return null;

            var queue = new Queue<Transform>();
            queue.Enqueue(root);
            while (queue.Count > 0)
            {
                Transform current = queue.Dequeue();
                if (current != root && string.Equals(current.name, name, StringComparison.OrdinalIgnoreCase))
                    return current;

                for (int i = 0; i < current.childCount; i++)
                    queue.Enqueue(current.GetChild(i));
            }

            return null;
        }

        private static bool IsModOwned(Transform transform)
        {
            for (Transform current = transform; current != null; current = current.parent)
            {
                string name = current.name ?? string.Empty;
                if (name.StartsWith("LGU_", StringComparison.Ordinal)
                    || name.StartsWith("Y4NGZ_", StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        private static string DescribeSprite(Sprite sprite)
        {
            return sprite == null
                ? "<none>"
                : $"'{sprite.name}' {sprite.rect.width:0}x{sprite.rect.height:0} border={sprite.border}";
        }

        private static bool ContainsIgnoreCase(string value, string fragment)
        {
            return !string.IsNullOrEmpty(value)
                && value.IndexOf(fragment, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
