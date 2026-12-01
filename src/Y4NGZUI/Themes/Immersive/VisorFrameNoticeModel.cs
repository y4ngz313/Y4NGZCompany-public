using System;
using System.Globalization;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The frame's two lower-right text lines, engine-free, in frame px (x right, y down): the pickup line (<c>+42 LARGE
    /// AXLE</c>) and the warning line (a triangle and one text). Each is centred as a whole on
    /// <see cref="VisorFrameLayout.CentreX"/> and follows the chin line: a fixed height above <see cref="VisorFrameRim.ChinY"/>
    /// at every x, which <see cref="Fit"/> turns into one lean and one bend per text. The approved pictures are in design
    /// px, 0.9220 of a frame px in x and 0.9846 in y; where a figure below differs from the build sheet, the picture's
    /// measured value is the one kept and the sheet's is named beside it.
    /// </summary>
    internal static class VisorFrameNoticeModel
    {
        private const float DesignPx = 0.9220f;

        // The pickup line.
        internal const float PickupAboveChin = 186f;
        internal const float PickupValueCap = 20.31f; // picture 20 design px (sheet 21)
        internal const float PickupValueLevel = 1f;
        internal const float PickupNameCap = 16.25f; // picture 16 design px (sheet 17)
        internal const float PickupNameLevel = 0.92f;
        internal const float PickupGap = 16.34f; // between the value's and the name's measured widths. The visible ink gap is 5.78 frame px (5.535 screen px) wider than this, which the widths do not account for: 16.34 + 5.78 = 22.12 frame px, X8's 21.18 screen px. The constant was 22 before; 22 - 16.34 = 5.66 is how far it moved, not that excess.
        internal const float PickupNameSpacing = 1.5f / DesignPx;

        // The pickup's life in seconds since its cue: it fades in while rising to rest, holds, then fades out.
        internal const float PickupFadeIn = 0.12f;
        internal const float PickupFadeOutAt = 3f; // the fade-out starts this long after the cue
        internal const float PickupFadeOut = 0.4f;
        internal const float PickupRiseStart = 8.13f; // px below the rest baseline at the cue; picture 8 design px (sheet 8)
        internal const float PickupRiseSeconds = 0.2f;

        // The warning line.
        internal const float WarningAboveChin = 227f; // 41 px over the pickup line; X8 41.34 screen px
        internal const float WarningCap = 16.25f; // picture 16 design px (sheet 17)
        internal const float WarningSpacing = 1.5f / DesignPx;
        internal const float WarningLead = 11.93f; // the layout box's left end left of the triangle's origin; picture 11 design px
        internal const float WarningTriangleToText = 24.55f; // the text's ink left right of the triangle's origin
        internal const float WarningTail = 1.5f; // the layout box's right end right of the text's ink
        internal const float WarningTriangleLift = -0.26f; // the triangle's origin above the baseline at its x; below it, its middle stands 7.33 screen px above the baseline as in X8
        internal const float WarningFadeIn = 0.15f;
        internal const float WarningFadeOut = 0.4f;

        private const string CollectedSuffix = " collected!";

        /// <summary>The baseline <paramref name="above"/> px over the chin line at frame x <paramref name="x"/>.</summary>
        internal static float Baseline(float x, float above) => VisorFrameRim.ChinY(x) - above;

        /// <summary>
        /// The one lean and bend that carry a text whose ink runs from <paramref name="left"/> to <paramref name="right"/> along
        /// the line <paramref name="above"/> px over the chin: the anchor is the middle of the ink on the line, and the
        /// quadratic <c>midY + slope * dx + bend * dx * dx</c> passes through the line at both ends of the ink. A zero width
        /// takes the chin's slope there and no bend.
        /// </summary>
        internal static void Fit(float left, float right, float above, out float midX, out float midY, out float slope, out float bend)
        {
            midX = (left + right) / 2f;
            midY = Baseline(midX, above);
            float half = (right - left) / 2f;
            if (!(half > 0f))
            {
                slope = VisorFrameRim.ChinSlope(midX);
                bend = 0f;
                return;
            }

            float lineLeft = Baseline(left, above);
            float lineRight = Baseline(right, above);
            slope = (lineRight - lineLeft) / (2f * half);
            bend = ((lineLeft + lineRight) / 2f - midY) / (half * half);
        }

        // ----------------------------------------------------------------------------------------------- the pickup line

        /// <summary>
        /// Where the value's ink and the name's ink start for their measured widths: value, <see cref="PickupGap"/> and name
        /// together are centred on the frame's centre. With no value or no name there is no gap; a width that is NaN or not
        /// positive counts as 0.
        /// </summary>
        internal static void PickupPlace(float valueWidth, float nameWidth, out float valueLeft, out float nameLeft)
        {
            if (!(valueWidth > 0f))
                valueWidth = 0f;
            if (!(nameWidth > 0f))
                nameWidth = 0f;
            float gap = valueWidth > 0f && nameWidth > 0f ? PickupGap : 0f;
            valueLeft = VisorFrameLayout.CentreX - (valueWidth + gap + nameWidth) / 2f;
            nameLeft = valueLeft + valueWidth + gap;
        }

        /// <summary>The pickup's alpha <paramref name="age"/> seconds after its cue: 0 before it and from its end, 1 while it holds.</summary>
        internal static float PickupAlpha(float age)
        {
            if (!(age > 0f))
                return 0f;
            if (age < PickupFadeIn)
                return age / PickupFadeIn;
            return 1f - Clamp01((age - PickupFadeOutAt) / PickupFadeOut);
        }

        /// <summary>How far under its rest baseline the pickup stands <paramref name="age"/> seconds after its cue, px: it settles upward, cubic ease-out.</summary>
        internal static float PickupRise(float age)
        {
            float left = 1f - Clamp01(age / PickupRiseSeconds);
            return PickupRiseStart * left * left * left;
        }

        /// <summary>True once the pickup has faded out.</summary>
        internal static bool PickupDone(float age) => age >= PickupFadeOutAt + PickupFadeOut;

        /// <summary>
        /// The held entry's alpha <paramref name="age"/> seconds after it appeared: it fades in as a pickup does, and
        /// <paramref name="sinceRelease"/> seconds after its release (0 or less while held) it fades out over the pickup's fade-out.
        /// </summary>
        internal static float HeldAlpha(float age, float sinceRelease)
        {
            if (!(age > 0f))
                return 0f;
            float faded = Clamp01(age / PickupFadeIn);
            return sinceRelease > 0f ? Math.Min(faded, 1f - Clamp01(sinceRelease / PickupFadeOut)) : faded;
        }

        /// <summary>The value line from the stock value text (<c>Value: $48</c> gives <c>+48</c>): <c>+</c> and its digits; empty when it has none.</summary>
        internal static string ValueText(string stockValue)
        {
            if (string.IsNullOrEmpty(stockValue))
                return string.Empty;
            int count = 0;
            for (int i = 0; i < stockValue.Length; i++)
            {
                if (stockValue[i] >= '0' && stockValue[i] <= '9')
                    count++;
            }

            if (count == 0)
                return string.Empty;
            var digits = new char[count + 1];
            digits[0] = '+';
            int at = 1;
            for (int i = 0; i < stockValue.Length; i++)
            {
                if (stockValue[i] >= '0' && stockValue[i] <= '9')
                    digits[at++] = stockValue[i];
            }

            return new string(digits);
        }

        /// <summary>
        /// The name line from the stock header (<c>Large axle collected!</c> gives <c>LARGE AXLE</c>): without its trailing
        /// <c> collected!</c>, in capitals; other text is only capitalised and null reads empty.
        /// </summary>
        internal static string NameText(string stockHeader)
        {
            if (string.IsNullOrEmpty(stockHeader))
                return string.Empty;
            string name = stockHeader.EndsWith(CollectedSuffix, StringComparison.Ordinal)
                ? stockHeader.Substring(0, stockHeader.Length - CollectedSuffix.Length)
                : stockHeader;
            return name.ToUpper(CultureInfo.InvariantCulture);
        }

        // ----------------------------------------------------------------------------------------------- the warning line

        /// <summary>
        /// The triangle's origin x for a text whose ink is <paramref name="textWidth"/> wide: the layout box (lead, triangle
        /// to text, the ink, tail) is centred on the frame's centre and the origin is <see cref="WarningLead"/> inside it.
        /// </summary>
        internal static float WarningOrigin(float textWidth) =>
            VisorFrameLayout.CentreX - (WarningLead + WarningTriangleToText + textWidth + WarningTail) / 2f + WarningLead;

        /// <summary>The text ink's left x: <see cref="WarningTriangleToText"/> right of the triangle's origin, or, with no triangle, the ink alone centred.</summary>
        internal static float WarningTextLeft(float textWidth, bool triangle) =>
            triangle ? WarningOrigin(textWidth) + WarningTriangleToText : VisorFrameLayout.CentreX - textWidth / 2f;

        /// <summary>The triangle's origin y: <see cref="WarningTriangleLift"/> above the warning baseline at the origin's x (below it when negative).</summary>
        internal static float WarningTriangleY(float originX) => Baseline(originX, WarningAboveChin) - WarningTriangleLift;

        /// <summary>The triangle's shear: the chin line's slope at its origin, so it leans with the line under it.</summary>
        internal static float WarningTriangleSlope(float originX) => VisorFrameRim.ChinSlope(originX);

        /// <summary>The warning's alpha <paramref name="age"/> seconds after it showed.</summary>
        internal static float WarningFadeInAlpha(float age) => Clamp01(age / WarningFadeIn);

        /// <summary>The warning's alpha <paramref name="sinceHide"/> seconds after its hide began.</summary>
        internal static float WarningFadeOutAlpha(float sinceHide) => 1f - Clamp01(sinceHide / WarningFadeOut);

        private static float Clamp01(float value) => value < 0f ? 0f : value > 1f ? 1f : value;
    }

    /// <summary>
    /// One text's place on the chin line (<see cref="VisorFrameNoticeModel.Fit"/>): the anchor in the middle of its ink on the
    /// baseline there, and the lean and bend a <see cref="VisorFrameLabel"/> takes.
    /// </summary>
    internal readonly struct VisorLineFit
    {
        internal readonly float X;
        internal readonly float Y;
        internal readonly float Slope;
        internal readonly float Bend;
        internal readonly float Half;

        private VisorLineFit(float x, float y, float slope, float bend, float half)
        {
            X = x;
            Y = y;
            Slope = slope;
            Bend = bend;
            Half = half;
        }

        /// <summary>The fit of a text whose ink starts at <paramref name="left"/> and is <paramref name="width"/> wide, <paramref name="above"/> px over the chin.</summary>
        internal static VisorLineFit Of(float left, float width, float above)
        {
            VisorFrameNoticeModel.Fit(left, left + width, above, out float x, out float y, out float slope, out float bend);
            return new VisorLineFit(x, y, slope, bend, width > 0f ? width / 2f : 0f);
        }

        /// <summary>The baseline's y <paramref name="dx"/> px right of the anchor, through the same offset the label's vertices take.</summary>
        internal float YAt(float dx) => Y - VisorLabelLean.Offset(dx, -Slope, -Bend);

        /// <summary>The lowest on the screen (greatest y) of the baseline's two ends.</summary>
        internal float Lowest => Math.Max(YAt(-Half), YAt(Half));

        /// <summary>The highest (least y) of the baseline's middle and two ends.</summary>
        internal float Highest => Math.Min(Y, Math.Min(YAt(-Half), YAt(Half)));
    }

    /// <summary>
    /// The pickup line's state: its texts and the time of its last cue. A new popup replaces both and starts the clock again,
    /// so one line never shows twice. A held entry (the scan's total) shows while no pickup is up, until it is released, and
    /// not while the warning line shows a notice (<see cref="NoticeShowing"/>): it stays held, draws nothing, and fades in
    /// again when the notice ends, as after a pickup. A pickup is never hidden by a notice.
    /// <see cref="Alpha"/>, <see cref="Rise"/> and <see cref="Done"/> move the line on to the time they are asked for, so
    /// they are asked at rising times and <see cref="Value"/> and <see cref="Name"/> are read after them.
    /// </summary>
    internal sealed class VisorPickupLine
    {
        private enum Entry
        {
            None,
            Pickup,
            Held
        }

        private Entry _entry;
        private float _start; // the shown entry's first moment: a pickup's cue, or when the held entry appeared
        private float _fadeFrom; // the held entry's fade-in clock: _start, or earlier by the alpha it climbs back from
        private bool _held;
        private string _heldValue = string.Empty;
        private string _heldName = string.Empty;
        private bool _releasing;
        private float _releasedAt;
        private bool _noticeShowing;

        /// <summary>True from a cue or a hold until <see cref="Clear"/>.</summary>
        internal bool Active => _entry != Entry.None;

        internal string Value { get; private set; } = string.Empty;

        internal string Name { get; private set; } = string.Empty;

        /// <summary>True while the line draws something: a pickup, or a held entry with no notice showing.</summary>
        internal bool Shows => _entry == Entry.Pickup || (_entry == Entry.Held && !_noticeShowing);

        /// <summary>
        /// Tells the line whether the warning line shows a notice at <paramref name="now"/>; the caller states it each time
        /// it uses the line, so nothing is kept for a surface that went away. A notice hides the held entry at once; when it
        /// ends the held entry fades in and rises again from that moment, or goes if it was released meanwhile.
        /// </summary>
        internal void NoticeShowing(bool showing, float now)
        {
            Settle(now);
            if (showing == _noticeShowing)
                return;

            _noticeShowing = showing;
            if (showing || _entry != Entry.Held)
                return;

            if (_held)
                Appear(now);
            else
                _entry = Entry.None;
        }

        /// <summary>
        /// A popup with the stock card's texts at <paramref name="now"/>; it replaces a held entry at once. With neither a
        /// value nor a name there is no popup: whatever popup showed is cleared and a held entry shows again.
        /// </summary>
        internal void Show(string stockValue, string stockHeader, float now)
        {
            Settle(now);
            string value = VisorFrameNoticeModel.ValueText(stockValue);
            string name = VisorFrameNoticeModel.NameText(stockHeader);
            if (value.Length > 0 || name.Length > 0)
            {
                Value = value;
                Name = name;
                _start = now;
                _entry = Entry.Pickup;
                return;
            }

            if (_entry == Entry.Held)
                return;

            Value = string.Empty;
            Name = string.Empty;
            _entry = Entry.None;
            if (_held)
                Appear(now);
        }

        /// <summary>
        /// Sets or updates the held entry. While no pickup is up the line shows it, fading in and rising the first time; a
        /// later call with other texts changes only the texts, and one during the release fade climbs back from the alpha
        /// it had, with no new rise. A pickup shows over it and the entry returns after the pickup.
        /// </summary>
        internal void Hold(string value, string words, float now)
        {
            Settle(now);
            _held = true;
            _heldValue = value ?? string.Empty;
            _heldName = words ?? string.Empty;
            if (_entry == Entry.Pickup)
                return;

            if (_entry == Entry.Held)
            {
                if (_releasing)
                {
                    _fadeFrom = now - Alpha(now) * VisorFrameNoticeModel.PickupFadeIn;
                    _releasing = false;
                }

                Value = _heldValue;
                Name = _heldName;
                return;
            }

            Appear(now);
        }

        /// <summary>The held entry fades out over the pickup's fade-out and is gone.</summary>
        internal void Release(float now)
        {
            Settle(now);
            if (!_held)
                return;

            _held = false;
            if (_entry == Entry.Held)
            {
                _releasing = true;
                _releasedAt = now;
            }
        }

        /// <summary>The held entry goes at once, with no fade (the scan handed back); a pickup up keeps showing.</summary>
        internal void ReleaseNow()
        {
            _held = false;
            if (_entry == Entry.Held)
                _entry = Entry.None;
        }

        internal void Clear()
        {
            _entry = Entry.None;
            _held = false;
        }

        internal float Alpha(float now)
        {
            Settle(now);
            return _entry == Entry.Pickup ? VisorFrameNoticeModel.PickupAlpha(now - _start)
                : _entry == Entry.Held ? (_noticeShowing ? 0f : VisorFrameNoticeModel.HeldAlpha(now - _fadeFrom, _releasing ? now - _releasedAt : 0f))
                : 0f;
        }

        internal float Rise(float now)
        {
            Settle(now);
            return _entry == Entry.None ? 0f : VisorFrameNoticeModel.PickupRise(now - _start);
        }

        /// <summary>True when nothing shows: no entry, a pickup that has faded out with nothing held, or a released entry that has faded out.</summary>
        internal bool Done(float now)
        {
            Settle(now);
            return _entry == Entry.None
                || (_entry == Entry.Pickup ? VisorFrameNoticeModel.PickupDone(now - _start)
                    : _releasing && now - _releasedAt >= VisorFrameNoticeModel.PickupFadeOut);
        }

        // The held entry appears at a pickup's end when one is held.
        private void Settle(float now)
        {
            if (_entry == Entry.Pickup && _held && VisorFrameNoticeModel.PickupDone(now - _start))
                Appear(_start + VisorFrameNoticeModel.PickupFadeOutAt + VisorFrameNoticeModel.PickupFadeOut);
        }

        private void Appear(float at)
        {
            _entry = Entry.Held;
            _start = at;
            _fadeFrom = at;
            _releasing = false;
            Value = _heldValue;
            Name = _heldName;
        }
    }
}
