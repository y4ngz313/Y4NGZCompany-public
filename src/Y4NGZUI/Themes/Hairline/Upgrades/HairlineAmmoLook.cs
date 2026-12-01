using System;

namespace Y4NGZUI.Themes.Hairline
{
    /// <summary>What Hairline's ammo part draws.</summary>
    internal enum HairlineAmmoKind
    {
        /// <summary>No ammo row.</summary>
        None,

        /// <summary>A magazine: the loaded count, the size, the reserve and a dash per round.</summary>
        Magazine,

        /// <summary>A rev meter: the percent or a prompt, and a fill.</summary>
        Rev,

        /// <summary>A tank meter, drawn as <see cref="Rev"/> under its own label.</summary>
        Tank,
    }

    /// <summary>The slice of the row envelope a corner mark sits in.</summary>
    internal enum HairlineAmmoSlice
    {
        /// <summary>The ammo row's slice, BetterArmory's <c>AmmoCounter</c>.</summary>
        Ammo,

        /// <summary>The throwable row's slice, BetterArmory's <c>ThrowableWidget</c>.</summary>
        Throwable,
    }

    /// <summary>One text of the ammo part, in 1080p px: x from the slice's right edge, baseline up from its bottom.</summary>
    internal readonly struct HairlineAmmoText
    {
        internal readonly bool Shown;
        internal readonly float Left;
        internal readonly float Right;
        internal readonly float Baseline;
        internal readonly float Size;

        internal HairlineAmmoText(bool shown, float left, float right, float baseline, float size)
        {
            Shown = shown;
            Left = left;
            Right = right;
            Baseline = baseline;
            Size = size;
        }
    }

    /// <summary>One stroke of the ammo part, in 1080p px: x from the slice's right edge, y up from its bottom.</summary>
    internal readonly struct HairlineAmmoBox
    {
        internal readonly float Left;
        internal readonly float Right;
        internal readonly float Bottom;
        internal readonly float Top;

        internal HairlineAmmoBox(float left, float right, float bottom, float top)
        {
            Left = left;
            Right = right;
            Bottom = bottom;
            Top = top;
        }

        internal float Width => Right - Left;

        internal float Height => Top - Bottom;
    }

    /// <summary>Where every part of the ammo part sits for one reading (<see cref="HairlineAmmoLook.Parts"/>).</summary>
    internal readonly struct HairlineAmmoParts
    {
        internal readonly HairlineAmmoText Label;
        internal readonly HairlineAmmoText Number;
        internal readonly HairlineAmmoText SizeText;
        internal readonly HairlineAmmoText Reserve;
        internal readonly HairlineAmmoText Prompt;
        internal readonly HairlineAmmoBox Ruler;
        internal readonly HairlineAmmoBox LeftTick;
        internal readonly HairlineAmmoBox RightTick;

        /// <summary>The dashes on the ruler.</summary>
        internal readonly int DashCount;

        /// <summary>False when the size is unknown: only the lit dashes draw.</summary>
        internal readonly bool UnlitDashes;

        /// <summary>The width the dashes share, gaps included: the ruler between its end ticks.</summary>
        internal readonly float DashSpan;

        internal readonly float DashWidth;
        internal readonly float DashGap;

        internal HairlineAmmoParts(
            HairlineAmmoText label, HairlineAmmoText number, HairlineAmmoText sizeText, HairlineAmmoText reserve, HairlineAmmoText prompt,
            HairlineAmmoBox ruler, HairlineAmmoBox leftTick, HairlineAmmoBox rightTick,
            int dashCount, bool unlitDashes, float dashSpan, float dashWidth, float dashGap)
        {
            Label = label;
            Number = number;
            SizeText = sizeText;
            Reserve = reserve;
            Prompt = prompt;
            Ruler = ruler;
            LeftTick = leftTick;
            RightTick = rightTick;
            DashCount = dashCount;
            UnlitDashes = unlitDashes;
            DashSpan = dashSpan;
            DashWidth = dashWidth;
            DashGap = dashGap;
        }

        /// <summary>Dash <paramref name="index"/>'s box; dashes run from the left end tick.</summary>
        internal HairlineAmmoBox Dash(int index)
        {
            float left = HairlineAmmoLook.ContentLeftPx + HairlineAmmoLook.TickWidthPx + index * (DashWidth + DashGap);
            return new HairlineAmmoBox(left, left + DashWidth,
                HairlineAmmoLook.DashBottomPx, HairlineAmmoLook.DashBottomPx + HairlineAmmoLook.DashHeightPx);
        }

        /// <summary>How much of dash <paramref name="index"/> a meter's <paramref name="fill"/> (0..1 of the span) covers, 0 to its width.</summary>
        internal float FillWidth(int index, float fill)
        {
            float covered = fill * DashSpan - index * (DashWidth + DashGap);
            return covered <= 0f ? 0f : Math.Min(covered, DashWidth);
        }
    }

    /// <summary>
    /// Hairline's compact ammo display (C2): the geometry, text, low, empty and shot rules of the ammo part
    /// Hairline draws from <c>HudAmmoReadout</c> while BetterArmory lays its rows out compact. Every length is
    /// 1080p px, row-local (BetterArmory scales its rows by screen height): x from the ammo slice's right
    /// edge, y up from its bottom. Text widths assume IBM Plex Mono's 0.6 em advance.
    ///
    /// <para>Engine-free and Core-free on purpose: <c>GlobalUiToggleRegression</c> links this file and runs the
    /// <c>HC2</c> rows against it.</para>
    /// </summary>
    internal static class HairlineAmmoLook
    {
        // ---------------------------------------------------------------- slice and texts

        /// <summary>The ammo slice's size: the whole envelope while only the ammo row shows.</summary>
        internal const float SliceWidthPx = 174f;

        internal const float SliceHeightPx = 42f;

        /// <summary>The content's left edge: the label and the ruler start here.</summary>
        internal const float ContentLeftPx = -168f;

        /// <summary>The content's right edge: the size, the reserve, a meter's percent and a prompt end here.</summary>
        internal const float ContentRightPx = -8f;

        /// <summary>IBM Plex Mono's advance, in em.</summary>
        internal const float AdvanceEm = 0.6f;

        /// <summary>The label, the size, the count and a prompt sit on this baseline.</summary>
        internal const float TopBaselinePx = 19f;

        /// <summary>The reserve sits on the ruler's baseline.</summary>
        internal const float ReserveBaselinePx = 3f;

        internal const float LabelSizePx = 12f;
        internal const float NumberSizePx = 26f;
        internal const float SizeTextSizePx = 14f;
        internal const float ReserveSizePx = 14f;
        internal const float PromptSizePx = 14f;

        /// <summary>The gap between the count's right edge and the size's left edge.</summary>
        internal const float NumberGapPx = 2f;

        /// <summary>The count and the reserve show at least this many places, ghost zeros in front.</summary>
        internal const int MinPlaces = 3;

        /// <summary>A meter's percent: three places and the sign (<c>062%</c>, <c>100%</c>).</summary>
        internal const int PercentChars = MinPlaces + 1;

        internal const string AmmoLabel = "AMMO";
        internal const string RevLabel = "REV";
        internal const string TankLabel = "TANK";

        // ---------------------------------------------------------------- ruler

        /// <summary>A magazine's ruler ends here while the reserve has three digits or fewer.</summary>
        internal const float RulerEndPx = -48f;

        /// <summary>The least gap between a magazine's ruler and a wider reserve.</summary>
        internal const float RulerReserveGapPx = 6f;

        internal const float RulerBottomPx = 3f;
        internal const float RulerLinePx = 1f;
        internal const float TickWidthPx = 1f;

        /// <summary>The end ticks rise from the ruler's bottom to y 12.</summary>
        internal const float TickHeightPx = 9f;

        internal const float DashBottomPx = 6f;
        internal const float DashHeightPx = 5f;

        /// <summary>The most dashes; a larger magazine lights them in proportion.</summary>
        internal const int MaxDashes = 30;

        /// <summary>The dashes of a magazine of unknown size (lit ones only) and of a meter.</summary>
        internal const int FixedDashes = 10;

        /// <summary>Up to this many dashes stand <see cref="DashGapPx"/> apart, more <see cref="DenseDashGapPx"/>.</summary>
        internal const int SpacedDashesMax = 20;

        internal const float DashGapPx = 2f;
        internal const float DenseDashGapPx = 1.5f;

        // ---------------------------------------------------------------- marks, shadow, alphas, motion

        internal const float CornerArmPx = 8f;
        internal const float CornerStrokePx = 1.5f;

        /// <summary>The drop shadow under every stroke, icon and owned text: black at this alpha.</summary>
        internal const float ShadowAlpha = 0.8f;

        /// <summary>The drop shadow's offset, right and down.</summary>
        internal const float ShadowOffsetPx = 1f;

        /// <summary>The ghost zeros' alpha over Ink.</summary>
        internal const float GhostAlpha = 0.22f;

        /// <summary>The reserve's sign: Hairline's InkDim alpha over Ink.</summary>
        internal const float DimAlpha = 0.55f;

        /// <summary>An unlit dash's alpha over Ink.</summary>
        internal const float UnlitDashAlpha = 0.3f;

        /// <summary>The count and the lit dashes fade between Ink and Accent over this long when the count turns low or back.</summary>
        internal const float LowFadeSeconds = 0.2f;

        /// <summary>A shot's flash: the count flashes Accent and the spent dashes fade out over this long.</summary>
        internal const float FlashSeconds = 0.15f;

        /// <summary>The reference screen height the px values are authored at.</summary>
        internal const float ReferenceHeightPx = 1080f;

        // ---------------------------------------------------------------- rich text

        /// <summary>Opens a ghost zero run: Ink at <see cref="GhostAlpha"/>.</summary>
        internal const string GhostOpen = "<color=#FCFCFC38>";

        /// <summary>Opens the reserve's sign: Ink at <see cref="DimAlpha"/>.</summary>
        internal const string DimOpen = "<color=#FCFCFC8C>";

        internal const string ColorClose = "</color>";

        /// <summary>A text buffer long enough for any count, percent, size or reserve.</summary>
        internal const int MaxTextChars = 64;

        // ---------------------------------------------------------------- reading

        /// <summary>True for a meter (<see cref="HairlineAmmoKind.Rev"/> or <see cref="HairlineAmmoKind.Tank"/>).</summary>
        internal static bool IsMeter(HairlineAmmoKind kind) => kind == HairlineAmmoKind.Rev || kind == HairlineAmmoKind.Tank;

        /// <summary>The label over the count; null with no ammo row.</summary>
        internal static string Label(HairlineAmmoKind kind)
        {
            switch (kind)
            {
                case HairlineAmmoKind.Magazine: return AmmoLabel;
                case HairlineAmmoKind.Rev: return RevLabel;
                case HairlineAmmoKind.Tank: return TankLabel;
                default: return null;
            }
        }

        /// <summary>Low: a known size and a quarter of it or less loaded, but not empty (17 rounds: low at 4).</summary>
        internal static bool IsLow(HairlineAmmoKind kind, int magazine, int size) =>
            kind == HairlineAmmoKind.Magazine && size > 0 && magazine > 0 && (long)magazine * 4 <= size;

        /// <summary>Empty: a magazine with nothing loaded.</summary>
        internal static bool IsEmpty(HairlineAmmoKind kind, int magazine) => kind == HairlineAmmoKind.Magazine && magazine <= 0;

        /// <summary>
        /// A shot: the same magazine weapon before and after, with fewer rounds loaded. Never the first reading
        /// (<paramref name="hasPrevious"/> false), a weapon change or a change of kind.
        /// </summary>
        internal static bool IsShot(bool hasPrevious, HairlineAmmoKind previousKind, int previousWeapon, int previousMagazine,
            HairlineAmmoKind kind, int weapon, int magazine) =>
            hasPrevious && previousKind == HairlineAmmoKind.Magazine && kind == HairlineAmmoKind.Magazine
            && previousWeapon == weapon && magazine < previousMagazine;

        /// <summary>The opening corner mark's slice: the envelope's top-left.</summary>
        internal static HairlineAmmoSlice OpeningMarkSlice(bool throwableShown) =>
            throwableShown ? HairlineAmmoSlice.Throwable : HairlineAmmoSlice.Ammo;

        /// <summary>The closing corner mark's slice: the envelope's bottom-right.</summary>
        internal static HairlineAmmoSlice ClosingMarkSlice(bool ammoShown) =>
            ammoShown ? HairlineAmmoSlice.Ammo : HairlineAmmoSlice.Throwable;

        // ---------------------------------------------------------------- geometry

        /// <summary>One character's advance at <paramref name="size"/>.</summary>
        internal static float Advance(float size) => size * AdvanceEm;

        /// <summary>The decimal digits of <paramref name="value"/>; 1 for 0 and anything below.</summary>
        internal static int Digits(int value)
        {
            int digits = 1;
            while (value >= 10)
            {
                value /= 10;
                digits++;
            }

            return digits;
        }

        /// <summary>The places <paramref name="value"/> shows in: its digits, at least <see cref="MinPlaces"/>.</summary>
        internal static int Places(int value) => Math.Max(MinPlaces, Digits(value));

        /// <summary>The characters of the size text (<c>/17</c>); 0 for an unknown size.</summary>
        internal static int SizeChars(int size) => size > 0 ? 1 + Digits(size) : 0;

        /// <summary>The characters of the reserve text (<c>+048</c>).</summary>
        internal static int ReserveChars(int reserve) => 1 + Places(reserve);

        /// <summary>The characters of the count: a magazine's places or a meter's percent; 0 with no ammo row.</summary>
        internal static int NumberChars(HairlineAmmoKind kind, int magazine) =>
            kind == HairlineAmmoKind.Magazine ? Places(magazine) : IsMeter(kind) ? PercentChars : 0;

        /// <summary>The reserve's left edge.</summary>
        internal static float ReserveLeftPx(int reserve) => ContentRightPx - ReserveChars(reserve) * Advance(ReserveSizePx);

        /// <summary>The ruler's right edge: a meter's runs to the content edge, a magazine's stops short of the reserve.</summary>
        internal static float RulerRightPx(HairlineAmmoKind kind, int reserve)
        {
            if (kind != HairlineAmmoKind.Magazine)
                return ContentRightPx;
            return Digits(reserve) <= MinPlaces ? RulerEndPx : ReserveLeftPx(reserve) - RulerReserveGapPx;
        }

        /// <summary>The dashes: one per round up to <see cref="MaxDashes"/>, or <see cref="FixedDashes"/> for a meter or an unknown size.</summary>
        internal static int DashCount(HairlineAmmoKind kind, int size)
        {
            if (kind == HairlineAmmoKind.None)
                return 0;
            return kind != HairlineAmmoKind.Magazine || size <= 0 ? FixedDashes : Math.Min(size, MaxDashes);
        }

        /// <summary>The gap between dashes.</summary>
        internal static float DashGap(int count) => count <= SpacedDashesMax ? DashGapPx : DenseDashGapPx;

        /// <summary>
        /// The lit dashes: one per loaded round for a known size up to <see cref="MaxDashes"/>, in proportion
        /// (rounded up) above it, and up to <see cref="FixedDashes"/> for an unknown size; none for a meter.
        /// </summary>
        internal static int LitDashes(HairlineAmmoKind kind, int magazine, int size)
        {
            if (kind != HairlineAmmoKind.Magazine || magazine <= 0)
                return 0;
            long lit = size > MaxDashes ? ((long)magazine * MaxDashes + size - 1) / size : magazine;
            return (int)Math.Min(lit, DashCount(kind, size));
        }

        /// <summary>
        /// Every part's place for one reading. <paramref name="promptLength"/> is a meter's prompt's characters,
        /// 0 for none; a prompt replaces the percent.
        /// </summary>
        internal static HairlineAmmoParts Parts(HairlineAmmoKind kind, int magazine, int size, int reserve, int promptLength)
        {
            bool shown = kind != HairlineAmmoKind.None;
            bool magazineKind = kind == HairlineAmmoKind.Magazine;
            bool prompt = IsMeter(kind) && promptLength > 0;

            string label = Label(kind);
            float labelAdvance = Advance(LabelSizePx) + LabelSizePx * HairlineUpgradesHudLook.LabelSpacing / 100f;
            float labelWidth = (label != null ? label.Length : 0) * labelAdvance;

            float sizeWidth = magazineKind ? SizeChars(size) * Advance(SizeTextSizePx) : 0f;
            float numberRight = magazineKind && size > 0 ? ContentRightPx - sizeWidth - NumberGapPx : ContentRightPx;
            float numberWidth = NumberChars(kind, magazine) * Advance(NumberSizePx);
            float promptWidth = promptLength * Advance(PromptSizePx);
            float reserveLeft = ReserveLeftPx(reserve);

            float rulerRight = RulerRightPx(kind, reserve);
            float tickTop = RulerBottomPx + TickHeightPx;
            int dashCount = DashCount(kind, size);
            float dashGap = DashGap(dashCount);
            float dashSpan = rulerRight - ContentLeftPx - 2f * TickWidthPx;
            float dashWidth = dashCount > 0 ? (dashSpan - dashGap * (dashCount - 1)) / dashCount : 0f;

            return new HairlineAmmoParts(
                new HairlineAmmoText(shown, ContentLeftPx, ContentLeftPx + labelWidth, TopBaselinePx, LabelSizePx),
                new HairlineAmmoText(shown && !prompt, numberRight - numberWidth, numberRight, TopBaselinePx, NumberSizePx),
                new HairlineAmmoText(magazineKind && size > 0, ContentRightPx - sizeWidth, ContentRightPx, TopBaselinePx, SizeTextSizePx),
                new HairlineAmmoText(magazineKind, reserveLeft, ContentRightPx, ReserveBaselinePx, ReserveSizePx),
                new HairlineAmmoText(prompt, ContentRightPx - promptWidth, ContentRightPx, TopBaselinePx, PromptSizePx),
                new HairlineAmmoBox(ContentLeftPx, rulerRight, RulerBottomPx, RulerBottomPx + RulerLinePx),
                new HairlineAmmoBox(ContentLeftPx, ContentLeftPx + TickWidthPx, RulerBottomPx, tickTop),
                new HairlineAmmoBox(rulerRight - TickWidthPx, rulerRight, RulerBottomPx, tickTop),
                dashCount, IsMeter(kind) || size > 0, dashSpan, dashWidth, dashGap);
        }

        /// <summary><paramref name="px"/> at 1080p as screen pixels at <paramref name="screenHeight"/>.</summary>
        internal static float ScreenPx(float px, float screenHeight) => px * screenHeight / ReferenceHeightPx;

        // ---------------------------------------------------------------- text

        /// <summary>The count into <paramref name="buffer"/> (<c>012</c>: the leading zero a ghost); returns the length.</summary>
        internal static int WriteNumber(char[] buffer, int value) => WriteGhosted(buffer, 0, value);

        /// <summary>A meter's percent into <paramref name="buffer"/> (<c>062%</c>); returns the length.</summary>
        internal static int WritePercent(char[] buffer, int percent)
        {
            int length = WriteGhosted(buffer, 0, percent);
            buffer[length++] = '%';
            return length;
        }

        /// <summary>The size into <paramref name="buffer"/> (<c>/17</c>); returns the length.</summary>
        internal static int WriteSize(char[] buffer, int size)
        {
            buffer[0] = '/';
            return WriteDigits(buffer, 1, Math.Max(0, size));
        }

        /// <summary>The reserve into <paramref name="buffer"/> (<c>+048</c>: the sign dim, the zero a ghost); returns the length.</summary>
        internal static int WriteReserve(char[] buffer, int reserve)
        {
            int length = Append(buffer, 0, DimOpen);
            buffer[length++] = '+';
            length = Append(buffer, length, ColorClose);
            return WriteGhosted(buffer, length, reserve);
        }

        private static int WriteGhosted(char[] buffer, int start, int value)
        {
            value = Math.Max(0, value);
            int ghosts = Places(value) - Digits(value);
            int length = start;
            if (ghosts > 0)
            {
                length = Append(buffer, length, GhostOpen);
                for (int i = 0; i < ghosts; i++)
                    buffer[length++] = '0';
                length = Append(buffer, length, ColorClose);
            }

            return WriteDigits(buffer, length, value);
        }

        private static int WriteDigits(char[] buffer, int start, int value)
        {
            int end = start + Digits(value);
            for (int i = end - 1; i >= start; i--)
            {
                buffer[i] = (char)('0' + value % 10);
                value /= 10;
            }

            return end;
        }

        private static int Append(char[] buffer, int start, string text)
        {
            text.CopyTo(0, buffer, start, text.Length);
            return start + text.Length;
        }
    }
}
