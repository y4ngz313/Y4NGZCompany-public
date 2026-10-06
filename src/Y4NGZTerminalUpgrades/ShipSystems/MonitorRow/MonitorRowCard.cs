using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Y4NGZCompany.ShipSystems.MonitorRow
{
    internal enum MonitorRowCardSemantic
    {
        Normal,
        Muted,
        Warning,
        Danger
    }

    /// <summary>
    /// One physical screen's worth of content. A tile carries at most a glyph,
    /// a short label, and one value: anything denser is unreadable at the real
    /// size of these screens.
    /// </summary>
    internal sealed class MonitorRowTile
    {
        internal string Label = string.Empty;
        internal string Value = string.Empty;
        // Icon support went with the page feeds (#659); tiles are only ever
        // blank now, but the render path still honours a texture if one is set.
        internal Texture Icon = null;
        internal MonitorRowCardSemantic Semantic;

        internal static MonitorRowTile Blank(MonitorRowCardSemantic semantic)
        {
            return new MonitorRowTile { Semantic = semantic };
        }
    }

    /// <summary>
    /// A belt's whole visual identity, carried as one value. The wipe used to
    /// take a headline and inherit its ribbon from shared constants, which
    /// meant a second belt could be added without ever choosing a colour and
    /// would then collide with the first in the page cache. Everything that
    /// changes a belt's pixels lives here and goes into its key.
    /// </summary>
    internal readonly struct MonitorRowBeltStyle
    {
        internal MonitorRowBeltStyle(
            Color ribbonStripe,
            Color ribbonGap,
            Color headline,
            int stripePixels,
            int gapPixels)
        {
            RibbonStripe = ribbonStripe;
            RibbonGap = ribbonGap;
            Headline = headline;
            StripePixels = stripePixels;
            GapPixels = gapPixels;
        }

        /// <summary>The amber the landing and takeoff wipe established.</summary>
        internal static readonly Color HazardAmber = new Color(1f, 0.86f, 0.05f, 1f);

        /// <summary>The near-black between the stripes.</summary>
        internal static readonly Color HazardGap = new Color(0.03f, 0.03f, 0.03f, 1f);

        /// <summary>
        /// The objective belt's blue. It is the surface flight-state accent
        /// rather than a fifth blue of its own, so a belt travelling across the
        /// row agrees with the quota, deadline and fuel faces beside it.
        /// </summary>
        internal static readonly Color ObjectiveBlue = new Color(0.16f, 0.72f, 1f, 1f);

        /// <summary>
        /// DANGER's red. It matches the battery-critical page's danger semantic
        /// on purpose: the belt warns that a saboteur is still working on the
        /// battery, and the page fires when they finish, so the two are one
        /// escalating sequence and should not read as different subjects.
        /// </summary>
        internal static readonly Color HazardRed = new Color(1f, 0.16f, 0.08f, 1f);

        internal Color RibbonStripe { get; }
        internal Color RibbonGap { get; }
        internal Color Headline { get; }
        internal int StripePixels { get; }
        internal int GapPixels { get; }

        /// <summary>
        /// A belt with no ribbon at all, for compositions that are their own
        /// graphic. The band still resolves so the cache key stays total.
        /// </summary>
        internal bool HasRibbon => RibbonStripe.a > 0f || RibbonGap.a > 0f;

        /// <summary>
        /// The diagonal hazard ribbon the landing and takeoff wipe established:
        /// equal stripe and gap on a 64px period, which divides the 704px belt
        /// tile eleven times and so crosses every seam without a step.
        /// </summary>
        internal static MonitorRowBeltStyle Hazard(Color stripe, Color gap, Color headline)
        {
            return new MonitorRowBeltStyle(stripe, gap, headline, 32, 32);
        }

        internal static MonitorRowBeltStyle Bare(Color headline)
        {
            return new MonitorRowBeltStyle(
                new Color(0f, 0f, 0f, 0f),
                new Color(0f, 0f, 0f, 0f),
                headline,
                32,
                32);
        }
    }

    /// <summary>
    /// A full-row page. Pages are always exactly one visible row wide and are
    /// laid out against measured face slots, so every tile sits inside one
    /// physical screen and no text crosses a bezel while the page is aligned.
    /// </summary>
    internal sealed class MonitorRowCard
    {
        internal string Key;
        internal int Width;
        internal MonitorRowCardSemantic Semantic;
        internal MonitorRowFaceSlot[] Slots = Array.Empty<MonitorRowFaceSlot>();
        internal readonly List<MonitorRowTile> Tiles = new List<MonitorRowTile>(4);

        /// <summary>
        /// Set only on the landing and takeoff wipe. A wipe page carries no
        /// tiles, no outline and no slots: it is one composition that repeats
        /// across the row and travels, so it is laid out from the page's left
        /// edge rather than onto the physical screens.
        /// </summary>
        internal string WipeHeadline;

        /// <summary>
        /// The belt's ribbon and headline colours, and its ribbon geometry.
        /// Meaningful only when <see cref="WipeHeadline"/> is set.
        /// </summary>
        internal MonitorRowBeltStyle BeltStyle;

        /// <summary>
        /// The ribbon period actually used, snapped onto a divisor of the belt
        /// tile. Resolved once at construction so the cache key and the render
        /// cannot disagree about it.
        /// </summary>
        internal MonitorRowHazardBand BeltBand;

        internal static MonitorRowCard Create(
            string category,
            MonitorRowCardSemantic semantic,
            MonitorRowPageLayout layout,
            params MonitorRowTile[] tiles)
        {
            MonitorRowCard card = new MonitorRowCard
            {
                Semantic = semantic,
                Slots = layout?.Slots ?? Array.Empty<MonitorRowFaceSlot>(),
                Width = layout?.PageWidth ?? MonitorRowStrip.VisibleWidthPixels
            };

            int capacity = Math.Max(1, card.Slots.Length);
            if (tiles != null)
            {
                for (int i = 0; i < tiles.Length && card.Tiles.Count < capacity; i++)
                {
                    if (tiles[i] != null) card.Tiles.Add(tiles[i]);
                }
            }

            // A page always fills the row. Unused screens stay lit with the
            // page's own frame so the row still reads as one instrument.
            while (card.Tiles.Count < capacity)
                card.Tiles.Add(MonitorRowTile.Blank(semantic));

            card.Key = BuildKey(category, semantic, card);
            return card;
        }

        /// <summary>
        /// One period of the travelling wipe. The same composition is rendered
        /// at two widths: a page-wide one for the sweep that enters and leaves
        /// it, and a ring-tiling one for the loop itself. Both lay out from the
        /// left edge, so the page-wide render is exactly what the tiled belt
        /// shows at the moment the entry sweep lands.
        /// </summary>
        internal static MonitorRowCard CreateWipe(
            string headline,
            int width,
            MonitorRowBeltStyle style)
        {
            MonitorRowHazardBand band = MonitorRowRingMath.ResolveHazardBand(
                style.StripePixels,
                style.GapPixels,
                MonitorRowStrip.BeltTileWidthPixels);

            MonitorRowCard card = new MonitorRowCard
            {
                Semantic = MonitorRowCardSemantic.Warning,
                Slots = Array.Empty<MonitorRowFaceSlot>(),
                Width = Math.Max(1, width),
                WipeHeadline = headline ?? string.Empty,
                BeltStyle = style,
                BeltBand = band
            };

            card.Key = MonitorRowRingMath.DescribeBelt(
                card.WipeHeadline,
                card.Width,
                Pack(style.RibbonStripe),
                Pack(style.RibbonGap),
                Pack(style.Headline),
                band);
            return card;
        }

        private static uint Pack(Color color)
        {
            Color32 packed = color;
            return MonitorRowRingMath.PackRgba(packed.r, packed.g, packed.b, packed.a);
        }

        private static string BuildKey(
            string category,
            MonitorRowCardSemantic semantic,
            MonitorRowCard card)
        {
            StringBuilder builder = new StringBuilder(category ?? "page");
            builder.Append('|').Append((int)semantic);
            builder.Append('|').Append(MonitorRowRingMath.DescribeSlots(card.Slots));
            for (int i = 0; i < card.Tiles.Count; i++)
            {
                MonitorRowTile tile = card.Tiles[i];
                builder.Append('|').Append(tile.Label)
                    .Append('|').Append(tile.Value)
                    .Append('|').Append((int)tile.Semantic)
                    .Append('|').Append(tile.Icon != null ? tile.Icon.GetInstanceID() : 0);
            }
            return builder.ToString();
        }
    }

    /// <summary>
    /// The measured page geometry for the currently claimed row. Rebuilt only
    /// when the face map changes, and carried in every page cache key.
    /// </summary>
    internal sealed class MonitorRowPageLayout
    {
        internal MonitorRowPageLayout(MonitorRowFaceSlot[] slots, int pageWidth)
        {
            Slots = slots ?? Array.Empty<MonitorRowFaceSlot>();
            PageWidth = Mathf.Max(1, pageWidth);
            Signature = MonitorRowRingMath.DescribeSlots(Slots);
        }

        internal MonitorRowFaceSlot[] Slots { get; }
        internal int PageWidth { get; }
        internal string Signature { get; }
        internal int FaceCount => Slots.Length;
        internal bool IsValid => Slots.Length > 0;
    }
}
