using System;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>Which quota banner the frame draws.</summary>
    internal enum VisorQuotaBannerKind
    {
        None,
        Days,
        NewQuota,
        Met,
    }

    /// <summary>A quota view element's colour: the frame's ink, or the warning colour.</summary>
    internal enum VisorQuotaInk
    {
        Frame,
        Warning,
    }

    /// <summary>One text of a quota view, centred on <see cref="X"/> with its baseline on the flat row <see cref="Y"/>; empty draws nothing.</summary>
    internal struct VisorQuotaText
    {
        internal string Text;
        internal float X;
        internal float Y;
        internal float Width; // n letters' advance plus n - 1 letter gaps
        internal float Cap;
        internal float Spacing; // extra advance after each letter
        internal float Level;
        internal VisorQuotaInk Ink;
    }

    /// <summary>One rule along the flat row <see cref="Y"/> from <see cref="X0"/> to <see cref="X1"/>.</summary>
    internal struct VisorQuotaRule
    {
        internal float X0;
        internal float X1;
        internal float Y;
        internal VisorQuotaInk Ink;
    }

    /// <summary>A rectangle in frame px; all zero when nothing is drawn.</summary>
    internal struct VisorQuotaBox
    {
        internal float Left;
        internal float Top;
        internal float Right;
        internal float Bottom;
    }

    /// <summary>
    /// The flat layout of a quota view (a quota banner, the fired screen) and where it lands on the glass: centred texts by slot,
    /// up to two rules, the warning triangle, the ink's box and the light's cover. A view lays it out again only on a change:
    /// <see cref="Begin"/>, its puts, then <see cref="End"/>. <see cref="Version"/> moves with every layout and
    /// <see cref="RulesVersion"/> only when a rule changed. A slot keeps one cap for the view's life. A text is measured
    /// monospaced, n letters of the measured advance per cap height plus n - 1 letter gaps; its box reaches from its bent row up
    /// by its cap. The text slots grow only for a layout that needs more.
    /// </summary>
    internal sealed class VisorQuotaLayout
    {
        // A box nothing was added to yet: any rectangle included widens it to that rectangle.
        private static readonly VisorQuotaBox Empty =
            new VisorQuotaBox { Left = float.MaxValue, Top = float.MaxValue, Right = float.MinValue, Bottom = float.MinValue };

        private readonly VisorQuotaRule[] _rules = new VisorQuotaRule[2];
        private VisorQuotaText[] _texts;
        private int _textCount;
        private int _ruleCount;
        private int _laidRules;
        private bool _rulesChanged;
        private float _advance = ImmersiveStyle.DefaultAdvancePerCap;
        private VisorQuotaBox _box, _cover;

        internal VisorQuotaLayout(int texts)
        {
            _texts = new VisorQuotaText[texts];
        }

        internal int Version { get; private set; }
        internal int RulesVersion { get; private set; }
        internal int TextCount => _textCount;
        internal int RuleCount => _ruleCount;

        /// <summary>True while the layout draws the warning triangle.</summary>
        internal bool Triangle { get; private set; }

        /// <summary>The triangle part's origin and shear on the glass (already bent), frame px.</summary>
        internal float TriangleX { get; private set; }
        internal float TriangleY { get; private set; }
        internal float TriangleSlope { get; private set; }

        /// <summary>Where the ink lies on the glass, bent.</summary>
        internal VisorQuotaBox Box => _box;

        /// <summary>The light's rectangle: the ink with its halo.</summary>
        internal VisorQuotaBox Cover => _cover;

        internal VisorQuotaText Text(int index) => _texts[index];

        internal VisorQuotaRule Rule(int index) => _rules[index];

        /// <summary>The font's advance per cap height, measured once per build; true when it changed. A value not above 0 is ignored.</summary>
        internal bool SetAdvance(float advancePerCap)
        {
            if (!(advancePerCap > 0f) || advancePerCap == _advance)
                return false;
            _advance = advancePerCap;
            return true;
        }

        internal float Width(string text, float cap, float spacing) =>
            text.Length == 0 ? 0f : text.Length * _advance * cap + (text.Length - 1) * spacing;

        /// <summary>Starts a layout of <paramref name="texts"/> empty slots, no rule and no triangle.</summary>
        internal void Begin(int texts)
        {
            Version++;
            if (_texts.Length < texts)
                Array.Resize(ref _texts, texts);
            for (int i = 0; i < texts; i++)
                _texts[i] = new VisorQuotaText { Text = string.Empty };
            _textCount = texts;
            _laidRules = 0;
            _rulesChanged = false;
            Triangle = false;
            _box = Empty;
            _cover = Empty;
        }

        /// <summary>Puts <paramref name="text"/> in slot <paramref name="index"/>, centred on x with its baseline on the flat row y; returns its width, 0 when empty.</summary>
        internal float Put(int index, string text, float x, float y, float cap, float spacing, float level, VisorQuotaInk ink)
        {
            float width = Width(text, cap, spacing);
            _texts[index] = new VisorQuotaText
            {
                Text = text, X = x, Y = y, Width = width, Cap = cap, Spacing = spacing, Level = level, Ink = ink,
            };
            if (width > 0f)
                Extend(x - width / 2f, x + width / 2f, y, cap, 0f);
            return width;
        }

        /// <summary>
        /// Puts the large heading in slot <paramref name="index"/> on the big words' row, between a rule above and below it centred on
        /// the frame that reach <paramref name="reach"/> past its ends. A warning heading is in the warning colour, its words
        /// <see cref="VisorQuotaBannerTable.UrgentShift"/> right of the centre and the warning triangle before them. Returns the
        /// words' width.
        /// </summary>
        internal float PutHeading(int index, string words, float spacing, float reach, bool warning)
        {
            const float centre = VisorFrameLayout.CentreX;
            VisorQuotaInk ink = warning ? VisorQuotaInk.Warning : VisorQuotaInk.Frame;
            float x = centre + (warning ? VisorQuotaBannerTable.UrgentShift : 0f);
            float width = Put(index, words, x, VisorQuotaBannerTable.WordsY, VisorQuotaBannerTable.WordsCap, spacing,
                VisorQuotaBannerTable.WordsLevel, ink);
            float half = width / 2f + reach;
            PutRule(centre - half, centre + half, VisorQuotaBannerTable.RuleTopY, ink);
            PutRule(centre - half, centre + half, VisorQuotaBannerTable.RuleBottomY, ink);
            if (warning)
                PutTriangle(x - width / 2f - VisorQuotaBannerTable.TriangleToText);
            return width;
        }

        internal void PutRule(float x0, float x1, float y, VisorQuotaInk ink)
        {
            VisorQuotaRule old = _rules[_laidRules];
            if (_laidRules >= _ruleCount || old.X0 != x0 || old.X1 != x1 || old.Y != y || old.Ink != ink)
                _rulesChanged = true;
            _rules[_laidRules++] = new VisorQuotaRule { X0 = x0, X1 = x1, Y = y, Ink = ink };
            float half = VisorQuotaBannerTable.RuleWidth / 2f;
            Extend(x0 - half, x1 + half, y, half, half);
        }

        /// <summary>Ends the layout: the rules' version and the light's cover.</summary>
        internal void End()
        {
            if (_laidRules != _ruleCount)
                _rulesChanged = true;
            _ruleCount = _laidRules;
            if (_rulesChanged)
                RulesVersion++;
            if (_box.Left > _box.Right)
            {
                _box = default;
                _cover = default;
                return;
            }

            float margin = VisorQuotaBannerTable.CoverMargin;
            Include(ref _cover, _box.Left - margin, _box.Top - margin, _box.Right + margin, _box.Bottom + margin);
        }

        // The triangle's middle stands its table distance above the big words' baseline at x, its origin below the middle by the
        // part's scaled middle height; then bent onto the glass, leaning with the row at the origin. The cover takes its scaled halo,
        // which reaches past the strokes' margin.
        private void PutTriangle(float x)
        {
            float scale = VisorQuotaBannerTable.TriangleScale;
            float flatY = VisorQuotaBannerTable.WordsY - VisorQuotaBannerTable.TriangleAboveBaseline + scale * VisorQuotaBannerTable.TriangleMiddle;
            float y = VisorGlassBend.Y(x, flatY);
            float slope = VisorGlassBend.Slope(x, flatY);
            Triangle = true;
            TriangleX = x;
            TriangleY = y;
            TriangleSlope = slope;

            float half = scale * VisorQuotaBannerTable.TriangleInkHalf;
            float lean = Math.Abs(slope) * half;
            float top = y - scale * VisorQuotaBannerTable.TriangleInkTop - lean;
            float bottom = y + scale * VisorQuotaBannerTable.TriangleInkBottom + lean;
            Include(ref _box, x - half, top, x + half, bottom);
            float halo = scale * VisorQuotaBannerTable.TriangleHalo;
            Include(ref _cover, x - half - halo, top - halo, x + half + halo, bottom + halo);
        }

        // Adds the span x0..x1 of the flat row y, bent, to the box: from above the bent row's highest point down to below its lowest,
        // read at both ends and at every rim sample between, where the bent row turns.
        private void Extend(float x0, float x1, float y, float above, float below)
        {
            float a = VisorGlassBend.Y(x0, y), b = VisorGlassBend.Y(x1, y);
            float high = Math.Min(a, b), low = Math.Max(a, b);
            for (int i = (int)Math.Floor(x0 / VisorGlassBend.Step - 0.5f) + 1; ; i++)
            {
                float x = VisorFrameRim.SampleX(i);
                if (!(x < x1))
                    break;
                if (!(x > x0))
                    continue;
                float row = VisorGlassBend.Y(x, y);
                high = Math.Min(high, row);
                low = Math.Max(low, row);
            }

            Include(ref _box, x0, high - above, x1, low + below);
        }

        private static void Include(ref VisorQuotaBox box, float left, float top, float right, float bottom)
        {
            box.Left = Math.Min(box.Left, left);
            box.Top = Math.Min(box.Top, top);
            box.Right = Math.Max(box.Right, right);
            box.Bottom = Math.Max(box.Bottom, bottom);
        }
    }

    /// <summary>
    /// The frame quota banners, engine-free: what vanilla's banner shows (through the <c>IHudQuotaBannersView</c> setters and the
    /// stock page seen each frame), laid out as the approved picture draws it (<see cref="Layout"/>, <see cref="VisorQuotaBannerTable"/>),
    /// and the banner's life, which follows the stock banner alone: <see cref="Step"/> fades it in over
    /// <see cref="VisorQuotaBannerTable.FadeIn"/> while its stock page shows and out over <see cref="VisorQuotaBannerTable.FadeOut"/>
    /// after, holding its last content until it is gone; a different banner starts its fade-in from nothing, and one caught up
    /// at an attach (<see cref="Catch"/>) shows at once. <see cref="End"/> (the ship's reset, its leaving, a disconnect) puts it
    /// down at once and forgets its texts.
    /// <para>
    /// The layout changes only when an input or the banner changes, so a steady banner writes nothing; a step and an unchanged
    /// input allocate nothing. Texts are upper-case without <c>!</c> or <c>:</c>.
    /// </para>
    /// </summary>
    internal sealed class VisorQuotaBannerModel
    {
        /// <summary>The banner's text slots in <see cref="Layout"/>.</summary>
        internal const int Words = 0, Foot = 1, Amount = 2, Head = 3, Number = 4, TextCount = 5;

        internal const string MetWords = "QUOTA REACHED";
        internal const string DaysCaption = "TO MEET PROFIT QUOTA";

        private readonly VisorQuotaLayout _layout = new VisorQuotaLayout(TextCount);

        // What the stock banner last showed: the setters' raw inputs and their normalised texts.
        private string _daysValueRaw, _daysLabelRaw, _quotaLabelRaw, _quotaValueRaw, _overtimeRaw;
        private string _days = string.Empty;
        private bool _daysNegative;
        private string _quotaLabel = string.Empty, _quotaValue = string.Empty;
        private string _bonusLabel = string.Empty, _bonusAmount = string.Empty;
        private bool _urgent;
        private bool _met;

        private VisorQuotaBannerKind _kind;
        private float _alpha;
        private float _clock = float.NaN;
        private bool _dirty = true;

        /// <summary>The banner drawn, fading out too; None draws nothing.</summary>
        internal VisorQuotaBannerKind Kind => _kind;

        /// <summary>The banner's alpha 0..1.</summary>
        internal float Alpha => _alpha;

        internal VisorQuotaLayout Layout => _layout;

        /// <summary>True while nothing is drawn and nothing waits to be laid out.</summary>
        internal bool Idle => _kind == VisorQuotaBannerKind.None && !_dirty;

        /// <summary>True for a stock alpha that counts as shown.</summary>
        internal static bool Shows(float stockAlpha) => stockAlpha > VisorQuotaBannerTable.VisibleAlpha;

        /// <summary>True when a frame needs its <see cref="Step"/>: the stock banner shows, or the banner is not <see cref="Idle"/>.</summary>
        internal bool Wakes(float stockAlpha) => Shows(stockAlpha) || !Idle;

        /// <summary>The font's advance per cap height, measured once per build.</summary>
        internal void SetAdvance(float advancePerCap)
        {
            if (_layout.SetAdvance(advancePerCap))
                _dirty = true;
        }

        /// <summary>
        /// Vanilla's one days text (such as <c>3 Days Left</c>) as <see cref="SetDaysLeft"/> takes it: the first word as the count,
        /// the rest after the spaces as the caption. A text with no space allocates nothing.
        /// </summary>
        internal static void SplitDays(string text, out string count, out string caption)
        {
            text = text ?? string.Empty;
            int end = 0;
            while (end < text.Length && !char.IsWhiteSpace(text[end]))
                end++;
            int start = end;
            while (start < text.Length && char.IsWhiteSpace(text[start]))
                start++;
            count = text.Substring(0, end);
            caption = text.Substring(start);
        }

        /// <summary>The days count (vanilla's first word, such as <c>3</c>) and its caption (such as <c>Days Left</c>).</summary>
        internal void SetDaysLeft(string value, string label)
        {
            if (string.Equals(value, _daysValueRaw, StringComparison.Ordinal) && string.Equals(label, _daysLabelRaw, StringComparison.Ordinal))
                return;
            _daysValueRaw = value;
            _daysLabelRaw = label;
            string count = Normalise(value);
            string caption = Normalise(label);
            _days = caption.Length == 0 ? count : count.Length == 0 ? caption : count + " " + caption;
            _daysNegative = Negative(count);
            _dirty = true;
        }

        /// <summary>The days banner's urgency: the warning colour and triangle while set.</summary>
        internal void SetUrgent(bool urgent)
        {
            if (urgent == _urgent)
                return;
            _urgent = urgent;
            _dirty = true;
        }

        /// <summary>The new quota's head (such as <c>New profit quota:</c>) and vanilla's counting amount (such as <c>$1,234</c>).</summary>
        internal void SetNewQuota(string label, string value)
        {
            if (string.Equals(label, _quotaLabelRaw, StringComparison.Ordinal) && string.Equals(value, _quotaValueRaw, StringComparison.Ordinal))
                return;
            _quotaLabelRaw = label;
            _quotaValueRaw = value;
            _quotaLabel = Normalise(label);
            _quotaValue = Normalise(value);
            _dirty = true;
        }

        /// <summary>
        /// Vanilla's bonus text (such as <c>Overtime bonus: $45</c>), empty while it does not show: the label before its last
        /// space and the amount after it, or all of it as the amount without a space.
        /// </summary>
        internal void SetOvertime(string text)
        {
            if (string.Equals(text, _overtimeRaw, StringComparison.Ordinal))
                return;
            _overtimeRaw = text;
            string bonus = Normalise(text);
            int cut = bonus.LastIndexOf(' ');
            _bonusLabel = cut < 0 ? string.Empty : bonus.Substring(0, cut).TrimEnd();
            _bonusAmount = cut < 0 ? bonus : bonus.Substring(cut + 1);
            _dirty = true;
        }

        /// <summary>True while the met page shows: the met stamp, or the bonus text.</summary>
        internal void SetMet(bool shown) => _met = shown;

        /// <summary>The ship's reset, its leaving or a disconnect: the banner goes at once and the texts it mirrored are forgotten.</summary>
        internal void End()
        {
            _alpha = 0f;
            _kind = VisorQuotaBannerKind.None;
            _daysValueRaw = _daysLabelRaw = _quotaLabelRaw = _quotaValueRaw = _overtimeRaw = null;
            _days = _quotaLabel = _quotaValue = _bonusLabel = _bonusAmount = string.Empty;
            _daysNegative = false;
            _met = false;
            _dirty = true;
            Lay();
        }

        /// <summary>
        /// The banner the stock page shows: none unless <paramref name="stockAlpha"/> <see cref="Shows"/>; else the days banner while
        /// its page shows (none for an empty or negative count), the new quota while its page shows, else the met banner while
        /// <see cref="SetMet"/> holds.
        /// </summary>
        internal VisorQuotaBannerKind Seen(float stockAlpha, bool daysShown, bool quotaShown)
        {
            if (!Shows(stockAlpha))
                return VisorQuotaBannerKind.None;
            if (daysShown)
                return _days.Length > 0 && !_daysNegative ? VisorQuotaBannerKind.Days : VisorQuotaBannerKind.None;
            if (quotaShown)
                return VisorQuotaBannerKind.NewQuota;
            return _met ? VisorQuotaBannerKind.Met : VisorQuotaBannerKind.None;
        }

        /// <summary>
        /// One frame at <paramref name="now"/> seconds with the stock banner's alpha and the pages seen (<see cref="Seen"/>): a new
        /// banner starts from nothing, a shown one fades in, a gone one fades out, and the layout follows any change; true when the
        /// layout's version moved. A new banner takes no fade from the seconds before it, so frames an idle banner skips cost
        /// nothing.
        /// </summary>
        internal bool Step(float stockAlpha, bool daysShown, bool quotaShown, float now)
        {
            float dt = now > _clock ? now - _clock : 0f;
            _clock = now;
            VisorQuotaBannerKind seen = Seen(stockAlpha, daysShown, quotaShown);
            if (seen != VisorQuotaBannerKind.None)
            {
                if (seen != _kind)
                {
                    _kind = seen;
                    _alpha = 0f;
                    _dirty = true;
                }
                else
                {
                    _alpha = Math.Min(1f, _alpha + dt / VisorQuotaBannerTable.FadeIn);
                }
            }
            else if (_kind != VisorQuotaBannerKind.None)
            {
                _alpha = Math.Max(0f, _alpha - dt / VisorQuotaBannerTable.FadeOut);
                if (_alpha <= 0f)
                {
                    _kind = VisorQuotaBannerKind.None;
                    _dirty = true;
                }
            }

            return Lay();
        }

        /// <summary>
        /// An attach or a rebuild at <paramref name="now"/>: a stock page already showing draws its banner at once at full alpha,
        /// so no blank banner stands over the stock view it hides; otherwise the banner is left to the next <see cref="Step"/>.
        /// True when the layout's version moved.
        /// </summary>
        internal bool Catch(float stockAlpha, bool daysShown, bool quotaShown, float now)
        {
            _clock = now;
            VisorQuotaBannerKind seen = Seen(stockAlpha, daysShown, quotaShown);
            if (seen != VisorQuotaBannerKind.None)
            {
                if (seen != _kind)
                {
                    _kind = seen;
                    _dirty = true;
                }

                _alpha = 1f;
            }

            return Lay();
        }

        /// <summary>
        /// <paramref name="text"/> trimmed and upper-case, without <c>!</c> or <c>:</c>; the same string, with no allocation, when
        /// nothing changes; empty for null.
        /// </summary>
        internal static string Normalise(string text)
        {
            if (string.IsNullOrEmpty(text))
                return string.Empty;

            int start = 0, end = text.Length;
            while (start < end && char.IsWhiteSpace(text[start]))
                start++;
            while (end > start && char.IsWhiteSpace(text[end - 1]))
                end--;
            bool same = start == 0 && end == text.Length;
            for (int i = start; same && i < end; i++)
                same = text[i] != '!' && text[i] != ':' && char.ToUpperInvariant(text[i]) == text[i];
            if (same)
                return text;

            var chars = new char[end - start];
            int count = 0;
            for (int i = start; i < end; i++)
            {
                if (text[i] != '!' && text[i] != ':')
                    chars[count++] = char.ToUpperInvariant(text[i]);
            }

            return new string(chars, 0, count).Trim();
        }

        // A count that reads as a negative whole number.
        private static bool Negative(string count)
        {
            if (count.Length < 2 || count[0] != '-')
                return false;
            for (int i = 1; i < count.Length; i++)
            {
                if (count[i] < '0' || count[i] > '9')
                    return false;
            }

            return true;
        }

        private bool Lay()
        {
            if (!_dirty)
                return false;
            _dirty = false;

            _layout.Begin(TextCount);
            const float centre = VisorFrameLayout.CentreX;
            switch (_kind)
            {
                case VisorQuotaBannerKind.Met:
                {
                    _layout.PutHeading(Words, MetWords, VisorQuotaBannerTable.MetSpacing, VisorQuotaBannerTable.MetReach, false);
                    float label = _layout.Width(_bonusLabel, VisorQuotaBannerTable.LabelCap, VisorQuotaBannerTable.RowLabelSpacing);
                    float amount = _layout.Width(_bonusAmount, VisorQuotaBannerTable.AmountCap, VisorQuotaBannerTable.AmountSpacing);
                    float gap = label > 0f && amount > 0f ? VisorQuotaBannerTable.RowGap : 0f;
                    float left = centre - (label + gap + amount) / 2f;
                    _layout.Put(Foot, _bonusLabel, left + label / 2f, VisorQuotaBannerTable.FootY, VisorQuotaBannerTable.LabelCap,
                        VisorQuotaBannerTable.RowLabelSpacing, VisorQuotaBannerTable.LabelLevel, VisorQuotaInk.Frame);
                    _layout.Put(Amount, _bonusAmount, left + label + gap + amount / 2f, VisorQuotaBannerTable.FootY,
                        VisorQuotaBannerTable.AmountCap, VisorQuotaBannerTable.AmountSpacing, VisorQuotaBannerTable.AmountLevel, VisorQuotaInk.Frame);
                    break;
                }
                case VisorQuotaBannerKind.NewQuota:
                {
                    _layout.Put(Head, _quotaLabel, centre, VisorQuotaBannerTable.HeadY, VisorQuotaBannerTable.LabelCap,
                        VisorQuotaBannerTable.LabelSpacing, VisorQuotaBannerTable.LabelLevel, VisorQuotaInk.Frame);
                    float number = _layout.Put(Number, _quotaValue, centre, VisorQuotaBannerTable.NumberY, VisorQuotaBannerTable.NumberCap, 0f,
                        VisorQuotaBannerTable.NumberLevel, VisorQuotaInk.Frame);
                    if (number > 0f)
                    {
                        float reach = number / 2f + VisorQuotaBannerTable.QuotaReach;
                        _layout.PutRule(centre - reach, centre + reach, VisorQuotaBannerTable.QuotaRuleY, VisorQuotaInk.Frame);
                    }

                    break;
                }
                case VisorQuotaBannerKind.Days:
                    _layout.PutHeading(Words, _days, VisorQuotaBannerTable.DaysSpacing, VisorQuotaBannerTable.DaysReach, _urgent);
                    _layout.Put(Foot, DaysCaption, centre, VisorQuotaBannerTable.FootY, VisorQuotaBannerTable.LabelCap,
                        VisorQuotaBannerTable.LabelSpacing, VisorQuotaBannerTable.LabelLevel, VisorQuotaInk.Frame);
                    break;
            }

            _layout.End();
            return true;
        }
    }
}
