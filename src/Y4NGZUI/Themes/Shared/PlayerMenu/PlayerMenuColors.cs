using System;

namespace Y4NGZUI.Themes.Shared
{
    /// <summary>#1523 H5: an RGB color in 0..1, engine-free so the regression project runs the tone rules.</summary>
    internal readonly struct PlayerMenuRgb : IEquatable<PlayerMenuRgb>
    {
        internal readonly float R;
        internal readonly float G;
        internal readonly float B;

        internal PlayerMenuRgb(float r, float g, float b)
        {
            R = r;
            G = g;
            B = b;
        }

        internal static readonly PlayerMenuRgb White = new PlayerMenuRgb(1f, 1f, 1f);

        internal static PlayerMenuRgb FromBytes(byte r, byte g, byte b) => new PlayerMenuRgb(r / 255f, g / 255f, b / 255f);

        /// <summary>The brightest channel (HSV value).</summary>
        internal float Max => MathF.Max(R, MathF.Max(G, B));

        /// <summary>Linear interpolation, as the consumer's <c>Color.Lerp</c> mixes its palette.</summary>
        internal static PlayerMenuRgb Mix(PlayerMenuRgb from, PlayerMenuRgb to, float t)
        {
            t = t < 0f ? 0f : t > 1f ? 1f : t;
            return new PlayerMenuRgb(from.R + (to.R - from.R) * t, from.G + (to.G - from.G) * t, from.B + (to.B - from.B) * t);
        }

        /// <summary>Within <see cref="PlayerMenuPalette.ToneMatch"/> per channel, so a color tag's byte rounding still matches.</summary>
        internal bool Near(PlayerMenuRgb other) =>
            MathF.Abs(R - other.R) <= PlayerMenuPalette.ToneMatch
            && MathF.Abs(G - other.G) <= PlayerMenuPalette.ToneMatch
            && MathF.Abs(B - other.B) <= PlayerMenuPalette.ToneMatch;

        public bool Equals(PlayerMenuRgb other) => R == other.R && G == other.G && B == other.B;

        public override bool Equals(object obj) => obj is PlayerMenuRgb other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                return (R.GetHashCode() * 397 ^ G.GetHashCode()) * 397 ^ B.GetHashCode();
            }
        }
    }

    /// <summary>
    /// #1523 H5: the stock colors the player menu draws from, rebuilt from the live preset palette the way
    /// Y4NGZUpgrades' <c>Palette</c> mixes them (Gold, Lore, the locked node text), so each stock tint is
    /// classed by what it means.
    /// </summary>
    internal readonly struct PlayerMenuPalette
    {
        // Y4NGZUpgrades' Palette: Gold = Lerp(Accent, white, 0.44), Lore = Lerp(Dim, Accent, 0.28),
        // RowButtonText = Lerp(Accent, white, 0.72), Locked = grey 0.56, and the locked node text is
        // Lerp(RowButtonText, Locked, 0.25).

        internal const float StockHighlightMix = 0.44f;
        internal const float StockLoreMix = 0.28f;
        internal const float StockRowTextMix = 0.72f;
        internal const float StockLockedTextMix = 0.25f;
        internal static readonly PlayerMenuRgb StockLocked = new PlayerMenuRgb(0.56f, 0.56f, 0.56f);

        /// <summary>Per-channel tone match: a hex color tag rounds each channel to the nearest byte.</summary>
        internal const float ToneMatch = 2.5f / 255f;

        /// <summary>Every channel at least this reads as white.</summary>
        internal const float WhiteFloor = 0.98f;

        /// <summary>A color whose brightest channel is below this reads as dim (muted and locked tints, dark text).</summary>
        internal const float DarkCeiling = 0.70f;

        private readonly PlayerMenuRgb _accent;
        private readonly PlayerMenuRgb _highlight;
        private readonly PlayerMenuRgb _dim;
        private readonly PlayerMenuRgb _muted;
        private readonly PlayerMenuRgb _lore;
        private readonly PlayerMenuRgb _lockedText;
        private readonly PlayerMenuRgb _warning;
        private readonly PlayerMenuRgb _danger;

        internal PlayerMenuPalette(PlayerMenuRgb accent, PlayerMenuRgb dim, PlayerMenuRgb muted,
            PlayerMenuRgb warning, PlayerMenuRgb danger)
        {
            _accent = accent;
            _highlight = PlayerMenuRgb.Mix(accent, PlayerMenuRgb.White, StockHighlightMix);
            _dim = dim;
            _muted = muted;
            _lore = PlayerMenuRgb.Mix(dim, accent, StockLoreMix);
            PlayerMenuRgb rowText = PlayerMenuRgb.Mix(accent, PlayerMenuRgb.White, StockRowTextMix);
            _lockedText = PlayerMenuRgb.Mix(rowText, StockLocked, StockLockedTextMix);
            _warning = warning;
            _danger = danger;
        }

        /// <summary>The stock Gold (the accent lifted toward white).</summary>
        internal PlayerMenuRgb Highlight => _highlight;

        /// <summary>The stock Lore tint (dim mixed toward the accent).</summary>
        internal PlayerMenuRgb Lore => _lore;

        /// <summary>The locked skill node's label tint.</summary>
        internal PlayerMenuRgb LockedText => _lockedText;

        /// <summary>
        /// Warning and danger first, then white, then the dim family (Dim, Muted, Lore, the locked grey and
        /// node text, or anything darker than <see cref="DarkCeiling"/>), then the
        /// highlight and the accent; anything else is body text.
        /// </summary>
        internal PlayerMenuTone Tone(PlayerMenuRgb c)
        {
            if (c.Near(_warning) || c.Near(_danger))
                return PlayerMenuTone.Danger;
            if (c.R >= WhiteFloor && c.G >= WhiteFloor && c.B >= WhiteFloor)
                return PlayerMenuTone.White;
            if (c.Near(_dim) || c.Near(_muted) || c.Near(_lore) || c.Near(StockLocked)
                || c.Near(_lockedText) || c.Max < DarkCeiling)
                return PlayerMenuTone.Dim;
            if (c.Near(_highlight))
                return PlayerMenuTone.Highlight;
            if (c.Near(_accent))
                return PlayerMenuTone.Accent;
            return PlayerMenuTone.Body;
        }
    }

    /// <summary>
    /// #1523 H5: splits a metric pair (<c>LABEL  VALUE</c>, one TMP text) into its label and value, one parsed
    /// character at a time: the label runs up to the first double space.
    /// </summary>
    internal struct PlayerMenuMetricSplit
    {
        private int _spaces;
        private bool _value;

        /// <summary>True while <paramref name="c"/> still belongs to the label; feed every parsed character in order.</summary>
        internal bool IsLabel(char c)
        {
            if (_value)
                return false;
            if (c != ' ')
            {
                _spaces = 0;
                return true;
            }

            _spaces++;
            if (_spaces >= 2)
                _value = true;
            return !_value;
        }
    }
}
