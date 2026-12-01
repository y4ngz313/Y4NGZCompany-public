using System;

namespace Y4NGZUI.Themes.Shared
{
    /// <summary>
    /// The engine-free half of the player menu's overflow guard: which texts it measures, what happens to a restyled
    /// text that no longer fits its rect and when it measures a text again. The smallest size TMP auto-size may reach is the
    /// theme's <c>floor</c> argument. <c>GlobalUiToggleRegression</c> links this file and runs the fit rows against it.
    /// </summary>
    internal static class PlayerMenuFitRule
    {
        // Local units a measured extent may exceed the rect by and still count as fitting: covers TMP's round-up
        // of preferred values to the next 0.01; TMP cuts a line as soon as it is wider, so nothing larger is safe.
        private const float FitTolerance = 0.02f;

        // How far a rect side, a size or a letter spacing may move before the guard measures the text again.
        private const float KeyEpsilon = 0.01f;

        /// <summary>
        /// What one measurement of a text read: its string, its rect, its auto-size flag, the size it measures at (TMP's
        /// <c>fontSizeMax</c> while auto-sizing, else <c>fontSize</c>), the letter spacing it was measured at and its font style
        /// (bold adds spacing to every glyph).
        /// </summary>
        internal readonly struct FitKey
        {
            internal readonly string Text;
            internal readonly float Width;
            internal readonly float Height;
            internal readonly bool AutoSizing;
            internal readonly float Size;
            internal readonly float Spacing;
            internal readonly int Style;

            internal FitKey(string text, float width, float height, bool autoSizing, float size, float spacing, int style)
            {
                Text = text;
                Width = width;
                Height = height;
                AutoSizing = autoSizing;
                Size = size;
                Spacing = spacing;
                Style = style;
            }
        }

        /// <summary>
        /// Which rules the guard runs on a text; false when it keeps the text as it is. Sentences get none. A text whose overflow
        /// mode cuts it (<paramref name="clips"/>: Ellipsis or Truncate) gets the width rule (<see cref="Fit"/>) and the line-box
        /// rule (<see cref="FitLineBox"/>, <paramref name="lineBox"/>): TMP draws nothing for a cut line whose box is taller than its
        /// rect. A text that overflows instead gets the width rule only where the theme fits those too
        /// (<paramref name="fitOverflow"/>), and never the line-box rule: a line taller than its rect still draws.
        /// </summary>
        internal static bool Measures(PlayerMenuText role, bool clips, bool fitOverflow, out bool lineBox)
        {
            bool sentence = role == PlayerMenuText.Paragraph;
            lineBox = !sentence && clips;
            return !sentence && (clips || fitOverflow);
        }

        /// <summary>
        /// What the overflow guard does to a restyled text. <paramref name="clips"/> and <paramref name="fitOverflow"/>:
        /// the text's overflow mode cuts it (Ellipsis or Truncate) and the theme also fits texts that overflow
        /// (<see cref="Measures"/>). <paramref name="available"/>: the rect's extent on the
        /// clipping axis (width for a single-line text, height for a wrapping one). <paramref name="needSpaced"/>
        /// and <paramref name="needUnspaced"/>: the preferred extent on that axis, in the same units as
        /// <paramref name="available"/>, with the role's letter spacing and with spacing 0 (height measured at the
        /// rect's width for a wrapping text). <paramref name="fontSize"/>: the consumer's (stock) size.
        /// <paramref name="floor"/>: the smallest size auto-size may reach. A text the guard does not measure and a rect not laid
        /// out yet (<paramref name="available"/> at or under 0) keep.
        /// </summary>
        internal static PlayerMenuFit Fit(
            PlayerMenuText role, bool clips, float available, float needSpaced, float needUnspaced, float fontSize, float floor,
            bool fitOverflow = false)
        {
            if (!Measures(role, clips, fitOverflow, out _) || available <= 0f)
                return PlayerMenuFit.Keep;
            if (needSpaced <= available + FitTolerance)
                return PlayerMenuFit.Keep;
            if (needUnspaced <= available + FitTolerance)
                return PlayerMenuFit.DropSpacing;
            return fontSize > floor ? PlayerMenuFit.AutoSize : PlayerMenuFit.DropSpacing;
        }

        /// <summary>
        /// The height half of the guard for a single-line text whose overflow mode cuts it (<see cref="Measures"/>).
        /// TMP's Ellipsis (and Truncate) draws nothing for a line whose box (ascent minus descent, about 1.3 em in IBM Plex Mono)
        /// is taller than the rect, however short the string is, so a width fit alone is not enough. <paramref name="availableHeight"/>:
        /// the rect's height (at or under 0: not laid out, or a wrapping text, whose height <see cref="Fit"/> already
        /// decides). <paramref name="lineBox"/>: the preferred height of the text, margins included as the rect's
        /// are. Texts without the line-box rule keep. A line box that fits keeps. One that does not is
        /// <see cref="PlayerMenuFit.AutoSize"/> when the stock size is above <paramref name="floor"/> and the box (it scales with
        /// the size) fits at the floor, so TMP auto-size shrinks the text until it fits both ways; otherwise nothing
        /// can fix it and <see cref="PlayerMenuFit.DropSpacing"/> (the end state of a width overflow at the floor,
        /// which changes no height) is the result: the slot is too short for the text, and the caller reports it.
        /// </summary>
        internal static PlayerMenuFit FitLineBox(
            PlayerMenuText role, bool clips, float availableHeight, float lineBox, float fontSize, float floor)
        {
            Measures(role, clips, false, out bool lineBoxRule);
            if (!lineBoxRule || availableHeight <= 0f)
                return PlayerMenuFit.Keep;
            if (lineBox <= availableHeight + FitTolerance)
                return PlayerMenuFit.Keep;
            bool fitsAtFloor = fontSize > floor && lineBox * (floor / fontSize) <= availableHeight + FitTolerance;
            return fitsAtFloor ? PlayerMenuFit.AutoSize : PlayerMenuFit.DropSpacing;
        }

        /// <summary>The stronger of two fits (<see cref="PlayerMenuFit"/> is ordered Keep, DropSpacing, AutoSize).</summary>
        internal static PlayerMenuFit Worse(PlayerMenuFit a, PlayerMenuFit b) => a >= b ? a : b;

        /// <summary>
        /// The fit a perk node's name line applies: the stronger of its own measured fit and its partner line's (a missing, inactive or
        /// empty partner counts as Keep, so <paramref name="partner"/> is Keep then), so both lines of one name draw at one size. A name
        /// line that auto-sizes lands at the floor: its rect is shorter than the font's line box at any size, so TMP's auto-size runs
        /// down to the minimum; pairing the fits therefore puts both lines at the floor whenever either shrinks.
        /// </summary>
        internal static PlayerMenuFit PairedFit(PlayerMenuFit own, PlayerMenuFit partner) => Worse(own, partner);

        /// <summary>
        /// Whether the guard measures a text again: it never measured it (<paramref name="measured"/> false), or
        /// <paramref name="now"/> differs from what the last measurement read (<paramref name="last"/>): the string, the rect, or
        /// what the consumer writes again when it re-renders the same label (the auto-size flag and the size, the letter
        /// spacing, the font style), which also undoes the guard's own auto-size.
        /// </summary>
        internal static bool MustRefit(bool measured, in FitKey last, in FitKey now) =>
            !measured
            || !string.Equals(last.Text, now.Text, StringComparison.Ordinal)
            || Moved(last.Width, now.Width) || Moved(last.Height, now.Height)
            || last.AutoSizing != now.AutoSizing || Moved(last.Size, now.Size)
            || Moved(last.Spacing, now.Spacing) || last.Style != now.Style;

        private static bool Moved(float last, float now) => Math.Abs(now - last) > KeyEpsilon;
    }
}
