using System;
using System.Globalization;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>
    /// What one pick-up row shows: the bracketed upper-case name and the fit it needs, the value (or none), the
    /// two-handed flag and the barcode pattern the name wears. Built once per grab by <see cref="From"/>. Engine-free.
    /// </summary>
    internal readonly struct HudPickupRowItem
    {
        /// <summary>The name fits at the large size up to this many glyphs, brackets included.</summary>
        internal const int FitFull = 22;

        /// <summary>The name fits at the small size up to this many glyphs, brackets included; a longer one is cut.</summary>
        internal const int FitSmall = 27;

        /// <summary>The value a tool or a body carries: the number line reads <c>#----</c>.</summary>
        internal const int NoValue = -1;

        internal const int MaxValue = 9999;

        private const string FallbackName = "ITEM";
        private const string BodyName = "BODY";
        private const string BodyPrefix = "BODY: ";
        private const string Ellipsis = "\u2026";
        private const string TwoHandedSuffix = "  TWO-HANDED";
        private const string NoNumberText = "#----";
        private const string NumberFormat = "'#'0000";

        private HudPickupRowItem(string name, bool smallName, int value, bool twoHanded, int barcode)
        {
            Name = name;
            SmallName = smallName;
            Value = value;
            TwoHanded = twoHanded;
            Barcode = barcode;
        }

        /// <summary>The name line: the upper-cased inner text in brackets, cut to the first glyphs plus an ellipsis when it is too long.</summary>
        internal string Name { get; }

        /// <summary>True when the name is drawn at the small size.</summary>
        internal bool SmallName { get; }

        /// <summary><see cref="NoValue"/>, or 0 to 9999.</summary>
        internal int Value { get; }

        internal bool TwoHanded { get; }

        /// <summary>The barcode pattern, 0 to <see cref="HudBarcode.Patterns"/> - 1.</summary>
        internal int Barcode { get; }

        /// <summary>
        /// A body shows <c>BODY: PLAYER</c> (or <c>BODY</c> with no player name) and no value; an item shows its name
        /// (<c>ITEM</c> when it has none), and its value only when it is scrap.
        /// </summary>
        internal static HudPickupRowItem From(string itemName, bool isScrap, int scrapValue, bool twoHanded, bool isBody, string bodyPlayerName)
        {
            string inner;
            if (isBody)
                inner = string.IsNullOrWhiteSpace(bodyPlayerName) ? BodyName : (BodyPrefix + bodyPlayerName).ToUpperInvariant();
            else
                inner = string.IsNullOrWhiteSpace(itemName) ? FallbackName : itemName.ToUpperInvariant();

            string name = "[" + inner + "]";
            bool small = false;
            if (name.Length > FitSmall)
            {
                // The first FitSmall - 2 glyphs, a surrogate pair never split, then the ellipsis and the bracket.
                int keep = FitSmall - 2;
                if (char.IsHighSurrogate(name[keep - 1]))
                    keep--;
                name = name.Substring(0, keep) + Ellipsis + "]";
                small = true;
            }
            else if (name.Length > FitFull)
            {
                small = true;
            }

            int value = isBody || !isScrap ? NoValue : Math.Max(0, Math.Min(MaxValue, scrapValue));
            return new HudPickupRowItem(name, small, value, twoHanded, HudBarcode.IndexFor(inner));
        }

        /// <summary>
        /// Begins the three text lines of a row for <paramref name="item"/>: the head (<paramref name="headLabel"/> at
        /// <paramref name="headAlpha"/>, then a dim <c>  TWO-HANDED</c> when two-handed), the name at full alpha, and the
        /// number (<c>#</c> and the leading zeros dim, the value's own digits not; a dim <c>#----</c> without a value).
        /// </summary>
        internal static void BeginLines(in HudPickupRowItem item, string headLabel, float headAlpha, float dim,
            HudDecodeLine head, HudDecodeLine name, HudDecodeLine number)
        {
            if (item.TwoHanded)
            {
                head.Begin(headLabel + TwoHandedSuffix, headAlpha);
                head.Run(headLabel.Length, dim);
            }
            else
            {
                head.Begin(headLabel, headAlpha);
            }

            name.Begin(item.Name, 1f);

            if (item.Value == NoValue)
            {
                number.Begin(NoNumberText, dim);
            }
            else
            {
                // Zero keeps its last digit.
                int value = item.Value;
                int zeros = value >= 1000 ? 0 : value >= 100 ? 1 : value >= 10 ? 2 : 3;
                number.Begin(value.ToString(NumberFormat, CultureInfo.InvariantCulture), dim);
                number.Run(zeros + 1, 1f);
            }
        }
    }
}
