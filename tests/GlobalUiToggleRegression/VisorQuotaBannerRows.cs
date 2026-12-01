using System;
using System.Text;
using Y4NGZUI.Themes.Immersive;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// The frame quota banners' engine-free rules (<see cref="VisorQuotaBannerModel"/>): what each stock banner becomes and where it
    /// sits on the flat page, the urgent look, the count-up's writes, the box on the glass, and the banner's life beside its stock
    /// page. Expected sizes are the approved picture's design px, converted here (x / 0.9220, y as (y - 12.5) / 0.9846, a cap
    /// height / 0.9846); the frame's centre column is 1280.
    /// </summary>
    internal static class VisorQuotaBannerRows
    {
        internal const float Advance = 0.8596f; // the frame font's advance per px of cap, as measured
        private const float Shown = 0.65f; // vanilla's ProfitQuotaMet group alpha
        internal const float Centre = 1280f;
        internal const float Px = 0.02f; // the table's rounding, frame px
        internal const float Step = 1f / 60f;
        internal const float BoxMargin = 3f; // the picture's box is measured to a few px; the rules' square ends reach past it

        private const int Words = VisorQuotaBannerModel.Words, Foot = VisorQuotaBannerModel.Foot, Amount = VisorQuotaBannerModel.Amount,
            Head = VisorQuotaBannerModel.Head, Number = VisorQuotaBannerModel.Number;
        private const VisorQuotaInk Ink = VisorQuotaInk.Frame, Warn = VisorQuotaInk.Warning;
        private const string QuotaLabel = "New profit quota:";

        internal static void Run(Action<bool, string> assert)
        {
            MetIsTheWordsBetweenTwoRules(assert);
            BonusRowIsCentredUnderTheWords(assert);
            NewQuotaIsTheHeadOverItsAmount(assert);
            ThreeDaysIsCalm(assert);
            OneDayOrFewerIsUrgent(assert);
            ClearedUrgencyTurnsCalm(assert);
            NegativeOrEmptyDaysDrawNothing(assert);
            CountUpWritesOnlyAChangedAmount(assert);
            WidestBannerFitsThePicturesBox(assert);
            DaysPageComesFirst(assert);
            BannerFadesWithItsStockPage(assert);
            AnotherBannerFadesInFromNothing(assert);
            EndRoundEndsAtOnceAndForgets(assert);
            LateAttachShowsAtOnce(assert);
            IdleBannerNeedsNoStep(assert);
            SteadyBannerAllocatesNothing(assert);
            TextsAreUpperCaseWithoutMarks(assert);
        }

        private static void MetIsTheWordsBetweenTwoRules(Action<bool, string> assert)
        {
            VisorQuotaBannerModel model = MetBanner(string.Empty);
            VisorQuotaLayout layout = model.Layout;
            float width = Width("QUOTA REACHED", 40f, 10f);
            float reach = width / 2f + X(40f);
            assert(model.Kind == VisorQuotaBannerKind.Met && Text(layout.Text(Words), "QUOTA REACHED", Centre, Y(640f), width, Ink)
                && layout.RuleCount == 2 && Rule(layout.Rule(0), Centre - reach, Centre + reach, Y(572f), Ink)
                && Rule(layout.Rule(1), Centre - reach, Centre + reach, Y(668f), Ink)
                && Blank(model, Foot) && Blank(model, Amount) && Blank(model, Head) && Blank(model, Number) && !layout.Triangle,
                "RE-B1: the met banner with no bonus is QUOTA REACHED (cap 40, gap 10) centred on design y 640 between two ink rules at 572 "
                + $"and 668 reaching 40 past its ends, and nothing else (got {Describe(model)}).");
        }

        private static void BonusRowIsCentredUnderTheWords(Action<bool, string> assert)
        {
            VisorQuotaBannerModel model = MetBanner("Overtime bonus: $45");
            VisorQuotaLayout layout = model.Layout;
            VisorQuotaText label = layout.Text(Foot), amount = layout.Text(Amount);
            float left = label.X - label.Width / 2f, right = amount.X + amount.Width / 2f;
            float gap = amount.X - amount.Width / 2f - (label.X + label.Width / 2f);
            bool row = label.Text == "OVERTIME BONUS" && amount.Text == "$45" && Near(label.Width, Width("OVERTIME BONUS", 12.5f, 4f))
                && Near(amount.Width, Width("$45", 21f, 2f)) && Near(gap, X(14f)) && Near((left + right) / 2f, Centre)
                && Near(label.Y, Y(712f)) && Near(amount.Y, Y(712f)) && label.Ink == Ink && amount.Ink == Ink
                && layout.Text(Words).Text == "QUOTA REACHED";
            string shown = Describe(model);
            model.SetOvertime(string.Empty);
            model.Step(Shown, false, false, Step);
            bool gone = Blank(model, Foot) && Blank(model, Amount) && layout.Text(Words).Text == "QUOTA REACHED" && layout.RuleCount == 2;
            assert(row && gone,
                "RE-B2: vanilla's 'Overtime bonus: $45' is the label OVERTIME BONUS (cap 12.5, gap 4) and $45 (cap 21, gap 2) 14 apart, "
                + $"centred together on design y 712 under the words, and goes when vanilla's bonus text does (got {shown}; then {Describe(model)}).");
        }

        private static void NewQuotaIsTheHeadOverItsAmount(Action<bool, string> assert)
        {
            VisorQuotaBannerModel model = QuotaBanner(QuotaLabel, "$1,234");
            VisorQuotaLayout layout = model.Layout;
            float width = Width("$1,234", 62f, 0f);
            float reach = width / 2f + X(70f);
            VisorQuotaBannerModel empty = QuotaBanner(QuotaLabel, string.Empty);
            assert(model.Kind == VisorQuotaBannerKind.NewQuota
                && Text(layout.Text(Head), "NEW PROFIT QUOTA", Centre, Y(560f), Width("NEW PROFIT QUOTA", 12.5f, 5f), Ink)
                && Text(layout.Text(Number), "$1,234", Centre, Y(650f), width, Ink)
                && layout.RuleCount == 1 && Rule(layout.Rule(0), Centre - reach, Centre + reach, Y(676f), Ink)
                && Blank(model, Words) && Blank(model, Foot) && Blank(model, Amount) && !layout.Triangle
                && empty.Kind == VisorQuotaBannerKind.NewQuota && empty.Layout.RuleCount == 0 && empty.Layout.Text(Head).Text == "NEW PROFIT QUOTA",
                "RE-B3: the new quota is NEW PROFIT QUOTA (cap 12.5, gap 5) on design y 560 over vanilla's amount (cap 62) on 650 and one "
                + $"rule on 676 reaching 70 past the amount; no amount draws no rule (got {Describe(model)}; empty {Describe(empty)}).");
        }

        private static void ThreeDaysIsCalm(Action<bool, string> assert)
        {
            VisorQuotaBannerModel model = DaysBanner("3 Days Left", false);
            VisorQuotaLayout layout = model.Layout;
            float width = Width("3 DAYS LEFT", 40f, 8f);
            float reach = width / 2f + X(50f);
            assert(model.Kind == VisorQuotaBannerKind.Days && Text(layout.Text(Words), "3 DAYS LEFT", Centre, Y(640f), width, Ink)
                && layout.RuleCount == 2 && Rule(layout.Rule(0), Centre - reach, Centre + reach, Y(572f), Ink)
                && Rule(layout.Rule(1), Centre - reach, Centre + reach, Y(668f), Ink)
                && Text(layout.Text(Foot), "TO MEET PROFIT QUOTA", Centre, Y(712f), Width("TO MEET PROFIT QUOTA", 12.5f, 5f), Ink)
                && Blank(model, Amount) && Blank(model, Head) && Blank(model, Number) && !layout.Triangle,
                "RE-B4: three days left is calm: 3 DAYS LEFT (cap 40, gap 8) in ink centred between ink rules at design y 572 and 668 "
                + $"reaching 50 past it, TO MEET PROFIT QUOTA on 712, no triangle (got {Describe(model)}).");
        }

        private static void OneDayOrFewerIsUrgent(Action<bool, string> assert)
        {
            foreach (string[] day in new[] { new[] { "1 Day Left", "1 DAY LEFT" }, new[] { "0 Days Left", "0 DAYS LEFT" } })
            {
                VisorQuotaBannerModel model = DaysBanner(day[0], true);
                VisorQuotaLayout layout = model.Layout;
                VisorQuotaText words = layout.Text(Words);
                float width = Width(day[1], 40f, 8f);
                float reach = width / 2f + X(50f);
                assert(model.Kind == VisorQuotaBannerKind.Days && Text(words, day[1], Centre + X(24f), Y(640f), width, Warn)
                    && layout.RuleCount == 2 && Rule(layout.Rule(0), Centre - reach, Centre + reach, Y(572f), Warn)
                    && Rule(layout.Rule(1), Centre - reach, Centre + reach, Y(668f), Warn)
                    && layout.Text(Foot).Text == "TO MEET PROFIT QUOTA" && layout.Text(Foot).Ink == Ink
                    && layout.Triangle && Near(layout.TriangleX, words.X - width / 2f - X(46f)),
                    $"RE-B5: '{day[0]}' while urgent draws its words and rules in the warning colour, the words 24 right of the centre, the "
                    + $"rules still centred, the caption in ink and the triangle 46 left of the words (got {Describe(model)}).");
            }
        }

        private static void ClearedUrgencyTurnsCalm(Action<bool, string> assert)
        {
            VisorQuotaBannerModel model = DaysBanner("1 Day Left", true);
            VisorQuotaLayout layout = model.Layout;
            int version = layout.Version;
            model.SetUrgent(false);
            model.Step(Shown, true, false, Step);
            VisorQuotaText words = layout.Text(Words);
            assert(layout.Version == version + 1 && words.Ink == Ink && Near(words.X, Centre) && !layout.Triangle
                && layout.Rule(0).Ink == Ink && layout.Rule(1).Ink == Ink,
                $"RE-B6: an urgency cleared on a shown days banner turns it calm in one layout: ink, centred, no triangle (got {Describe(model)}).");
        }

        private static void NegativeOrEmptyDaysDrawNothing(Action<bool, string> assert)
        {
            VisorQuotaBannerModel negative = DaysBanner("-1 Days Left", false);
            VisorQuotaBannerModel empty = DaysBanner(string.Empty, false);
            float now = 0f;
            for (int i = 0; i < 30; i++)
            {
                now += Step;
                negative.Step(Shown, true, false, now);
                empty.Step(Shown, true, false, now);
            }

            assert(negative.Kind == VisorQuotaBannerKind.None && negative.Alpha == 0f && negative.Layout.RuleCount == 0 && Blank(negative, Words)
                && empty.Kind == VisorQuotaBannerKind.None && empty.Alpha == 0f && empty.Layout.RuleCount == 0,
                $"RE-B7: a negative days count or no days text draws nothing while its page shows (got {Describe(negative)}; {Describe(empty)}).");
        }

        private static void CountUpWritesOnlyAChangedAmount(Action<bool, string> assert)
        {
            VisorQuotaBannerModel model = QuotaBanner(QuotaLabel, "$0");
            VisorQuotaLayout layout = model.Layout;
            int version = layout.Version;
            model.SetNewQuota(QuotaLabel, "$0");
            model.Step(Shown, false, true, Step);
            bool unchanged = layout.Version == version;
            model.SetNewQuota(QuotaLabel, "$120");
            model.Step(Shown, false, true, 2f * Step);
            string written = layout.Text(Number).Text;
            bool stepped = layout.Version == version + 1 && written == "$120";
            int rules = layout.RulesVersion;
            model.SetNewQuota(QuotaLabel, new string("$120".ToCharArray()));
            model.Step(Shown, false, true, 3f * Step);
            bool equal = layout.Version == version + 1 && ReferenceEquals(layout.Text(Number).Text, written);
            model.SetNewQuota(QuotaLabel, "$125");
            model.Step(Shown, false, true, 4f * Step);
            bool sameRule = layout.Version == version + 2 && layout.RulesVersion == rules && layout.Text(Number).Text == "$125";
            assert(unchanged && stepped && equal && sameRule,
                "RE-B8: the count-up lays out once per changed amount and never for an unchanged one (an equal text keeps the written "
                + $"string), and an amount of the same length keeps its rule (unchanged {unchanged}, stepped {stepped}, equal {equal}, "
                + $"same rule {sameRule}).");
        }

        private static void WidestBannerFitsThePicturesBox(Action<bool, string> assert)
        {
            VisorQuotaBannerModel model = MetBanner("Overtime bonus: $45");
            VisorQuotaBox box = model.Layout.Box, cover = model.Layout.Cover;
            bool inside = box.Left >= 943f - BoxMargin && box.Right <= 1615f + BoxMargin && box.Top >= 561f - BoxMargin
                && box.Bottom <= 715f + BoxMargin;
            bool fills = box.Left <= 943f + BoxMargin && box.Right >= 1615f - BoxMargin && box.Top <= 561f + BoxMargin
                && box.Bottom >= Y(712f) - Px;
            bool covered = cover.Left < box.Left && cover.Top < box.Top && cover.Right > box.Right && cover.Bottom > box.Bottom;
            assert(inside && fills && covered,
                $"RE-B9: the widest banner (met with a bonus) on the glass fills the picture's box 943..1615 x 561..715 within {BoxMargin} px "
                + "(its bottom is the bonus row's baseline), and the light covers it with a margin (got "
                + $"{box.Left:F2}..{box.Right:F2} x {box.Top:F2}..{box.Bottom:F2}, cover {cover.Left:F2}..{cover.Right:F2} x {cover.Top:F2}..{cover.Bottom:F2}).");
        }

        private static void DaysPageComesFirst(Action<bool, string> assert)
        {
            VisorQuotaBannerModel model = Model();
            model.SetDaysLeft("3", "Days Left");
            model.SetMet(true);
            bool days = model.Seen(Shown, true, true) == VisorQuotaBannerKind.Days;
            bool quota = model.Seen(Shown, false, true) == VisorQuotaBannerKind.NewQuota;
            bool met = model.Seen(Shown, false, false) == VisorQuotaBannerKind.Met;
            bool hidden = model.Seen(0.02f, true, true) == VisorQuotaBannerKind.None && model.Seen(0.021f, true, false) == VisorQuotaBannerKind.Days;
            model.SetMet(false);
            bool none = model.Seen(Shown, false, false) == VisorQuotaBannerKind.None;
            assert(days && quota && met && hidden && none,
                "RE-B10: the days page wins over the new quota and the new quota over the met stamp; no page shown draws nothing, and a "
                + $"stock root at alpha 0.02 or less counts as hidden (days {days}, quota {quota}, met {met}, hidden {hidden}, none {none}).");
        }

        private static void BannerFadesWithItsStockPage(Action<bool, string> assert)
        {
            VisorQuotaBannerModel model = Model();
            model.SetDaysLeft("3", "Days Left");
            float now = 0f;
            model.Step(0f, true, false, now);
            bool waits = model.Kind == VisorQuotaBannerKind.None && model.Alpha == 0f;
            model.Step(Shown, true, false, now += Step);
            bool appears = model.Kind == VisorQuotaBannerKind.Days && model.Alpha == 0f;
            model.Step(Shown, true, false, now += 0.075f);
            bool half = Near(model.Alpha, 0.5f, 0.001f);
            model.Step(Shown, true, false, now += 0.075f);
            bool full = Near(model.Alpha, 1f, 0.0001f);
            int version = model.Layout.Version;
            for (int i = 0; i < 120; i++)
                model.Step(Shown, true, false, now += Step);
            bool still = model.Layout.Version == version && model.Alpha == 1f;
            model.Step(Shown, false, false, now += 0.2f);
            bool fading = Near(model.Alpha, 0.5f, 0.001f) && model.Layout.Version == version && model.Layout.Text(Words).Text == "3 DAYS LEFT";
            model.Step(0f, false, false, now += 0.25f);
            bool gone = model.Kind == VisorQuotaBannerKind.None && model.Alpha == 0f && Blank(model, Words) && model.Layout.RuleCount == 0;
            assert(waits && appears && half && full && still && fading && gone,
                "RE-B11: the banner shows only while its stock page does: it fades in over 0.15 s, holds still, and fades out over 0.4 s "
                + $"keeping its content until it is gone (waits {waits}, appears {appears}, half {half}, full {full}, still {still}, "
                + $"fading {fading}, gone {gone}).");
        }

        private static void AnotherBannerFadesInFromNothing(Action<bool, string> assert)
        {
            VisorQuotaBannerModel model = MetBanner("Overtime bonus: $45");
            float now = 0f;
            model.Step(Shown, false, false, now += 0.2f);
            bool met = model.Alpha == 1f;
            model.SetNewQuota(QuotaLabel, "$0");
            model.Step(Shown, false, true, now += Step);
            bool restarts = model.Kind == VisorQuotaBannerKind.NewQuota && model.Alpha == 0f && Blank(model, Words)
                && model.Layout.Text(Number).Text == "$0";
            model.Step(Shown, false, true, now += 0.15f);
            bool full = Near(model.Alpha, 1f, 0.0001f);
            assert(met && restarts && full,
                "RE-B12: the met banner giving way to the new quota draws the new quota alone, fading in from nothing over 0.15 s "
                + $"(met {met}, restarts {restarts}, full {full}; {Describe(model)}).");
        }

        private static void EndRoundEndsAtOnceAndForgets(Action<bool, string> assert)
        {
            VisorQuotaBannerModel model = DaysBanner("1 Day Left", true);
            VisorQuotaLayout layout = model.Layout;
            float now = 0f;
            model.Step(Shown, true, false, now += 0.2f);
            model.End();
            bool atOnce = model.Kind == VisorQuotaBannerKind.None && model.Alpha == 0f && Blank(model, Words) && layout.RuleCount == 0
                && !layout.Triangle;
            bool forgotten = model.Seen(Shown, true, false) == VisorQuotaBannerKind.None;
            model.End();
            bool again = model.Kind == VisorQuotaBannerKind.None && model.Alpha == 0f && Blank(model, Words) && layout.RuleCount == 0;
            // The attachment mirrors the stock text again before its next step; the banner follows the stock page from nothing.
            model.SetDaysLeft("1", "Day Left");
            model.Step(Shown, true, false, now += Step);
            bool follows = model.Kind == VisorQuotaBannerKind.Days && model.Alpha == 0f && layout.Text(Words).Text == "1 DAY LEFT";
            model.Step(Shown, true, false, now += 0.15f);
            bool back = Near(model.Alpha, 1f, 0.0001f);
            assert(atOnce && forgotten && again && follows && back,
                "RE-B13: EndRound puts a shown banner down at once and forgets the mirrored texts, a second call draws nothing more, and "
                + "a stock page still showing is followed again from nothing once its text is mirrored "
                + $"(at once {atOnce}, forgotten {forgotten}, again {again}, follows {follows}, back {back}).");
        }

        private static void LateAttachShowsAtOnce(Action<bool, string> assert)
        {
            VisorQuotaBannerModel.SplitDays("3 Days Left", out string count, out string caption);
            VisorQuotaBannerModel late = Model();
            late.SetDaysLeft(count, caption);
            late.Catch(Shown, true, false, 10f);
            bool atOnce = late.Kind == VisorQuotaBannerKind.Days && late.Alpha == 1f && late.Layout.Text(Words).Text == "3 DAYS LEFT"
                && late.Layout.RuleCount == 2;
            VisorQuotaBannerModel hidden = Model();
            hidden.SetDaysLeft(count, caption);
            hidden.Catch(0f, false, false, 10f);
            bool waits = hidden.Kind == VisorQuotaBannerKind.None && hidden.Alpha == 0f;
            VisorQuotaBannerModel rebuilt = DaysBanner("3 Days Left", false);
            rebuilt.Step(Shown, true, false, 0.075f);
            rebuilt.Catch(Shown, true, false, 5f);
            bool rebuiltFull = rebuilt.Alpha == 1f && rebuilt.Kind == VisorQuotaBannerKind.Days;
            rebuilt.Step(Shown, false, false, 5f + Step);
            bool noJump = rebuilt.Alpha > 0.9f;
            assert(atOnce && waits && rebuiltFull && noJump,
                "RE-B14: an attach or a rebuild while the stock page already shows draws its banner at once at full alpha; with no page "
                + "shown it waits; the time before the catch-up takes no fade "
                + $"(at once {atOnce}, waits {waits}, rebuilt {rebuiltFull}, no jump {noJump}; {Describe(late)}).");
        }

        private static void IdleBannerNeedsNoStep(Action<bool, string> assert)
        {
            VisorQuotaBannerModel model = Model();
            model.Step(0f, false, false, 0f);
            bool idle = model.Idle && !model.Wakes(0f) && !model.Wakes(0.02f) && model.Wakes(Shown);
            model.SetUrgent(true);
            bool woken = model.Wakes(0f);
            model.Step(0f, false, false, Step);
            bool asleep = !model.Wakes(0f);
            model.SetDaysLeft("3", "Days Left");
            float now = Step;
            model.Step(Shown, true, false, now += Step);
            bool busy = model.Wakes(0f);
            model.Step(0f, false, false, now += 0.5f);
            bool idleAgain = model.Kind == VisorQuotaBannerKind.None && !model.Wakes(0f);
            assert(idle && woken && asleep && busy && idleAgain,
                "RE-B15: with no banner drawn and the stock root hidden the ticker's frame is one read of the stock root's alpha and no "
                + "step; an input that changes the layout wakes it for one step, and a banner is idle again once it faded out "
                + $"(idle {idle}, woken {woken}, asleep {asleep}, busy {busy}, idle again {idleAgain}).");
        }

        private static void SteadyBannerAllocatesNothing(Action<bool, string> assert)
        {
            VisorQuotaBannerModel model = Model();
            const string value = "$1,234", bonus = "Overtime bonus: $45";
            float now = 0f;
            for (int i = 0; i < 60; i++)
                Mirror(model, value, bonus, now += Step);

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++)
                Mirror(model, value, bonus, now += Step);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            assert(allocated == 0L && model.Kind == VisorQuotaBannerKind.NewQuota && model.Alpha == 1f,
                $"RE-B16: a steady banner mirrored and stepped each frame allocates nothing (got {allocated} bytes over 1000 frames; {Describe(model)}).");
        }

        private static void TextsAreUpperCaseWithoutMarks(Action<bool, string> assert)
        {
            const string normal = "QUOTA REACHED";
            bool same = ReferenceEquals(VisorQuotaBannerModel.Normalise(normal), normal);
            bool marks = VisorQuotaBannerModel.Normalise("  New profit quota: ") == "NEW PROFIT QUOTA"
                && VisorQuotaBannerModel.Normalise("0 Days Left!") == "0 DAYS LEFT" && VisorQuotaBannerModel.Normalise(null).Length == 0;
            VisorQuotaBannerModel.SplitDays("1 Day Left", out string count, out string caption);
            VisorQuotaBannerModel.SplitDays("12", out string bare, out string none);
            bool split = count == "1" && caption == "Day Left" && bare == "12" && none.Length == 0;
            VisorQuotaBannerModel thousands = MetBanner("Overtime bonus: $1,045");
            VisorQuotaBannerModel alone = MetBanner("$45");
            bool bonus = thousands.Layout.Text(Foot).Text == "OVERTIME BONUS" && thousands.Layout.Text(Amount).Text == "$1,045"
                && Blank(alone, Foot) && alone.Layout.Text(Amount).Text == "$45" && Near(alone.Layout.Text(Amount).X, Centre);
            assert(same && marks && split && bonus,
                "RE-B17: texts are trimmed and upper-case without '!' or ':' (an already normal text is kept as it is), the days text "
                + "splits at its first space, and the bonus at its last, a bare amount standing alone and centred "
                + $"(same {same}, marks {marks}, split {split}, bonus {bonus}).");
        }

        private static VisorQuotaBannerModel Model()
        {
            var model = new VisorQuotaBannerModel();
            model.SetAdvance(Advance);
            return model;
        }

        // A model that mirrored vanilla's days text as the attachment does and stepped once with the days page shown.
        private static VisorQuotaBannerModel DaysBanner(string stock, bool urgent)
        {
            VisorQuotaBannerModel model = Model();
            VisorQuotaBannerModel.SplitDays(stock, out string count, out string caption);
            model.SetDaysLeft(count, caption);
            model.SetUrgent(urgent);
            model.Step(Shown, true, false, 0f);
            return model;
        }

        // A model that mirrored vanilla's bonus text (empty while it does not show) and stepped once with the met stamp shown.
        private static VisorQuotaBannerModel MetBanner(string bonus)
        {
            VisorQuotaBannerModel model = Model();
            model.SetOvertime(bonus);
            model.SetMet(true);
            model.Step(Shown, false, false, 0f);
            return model;
        }

        private static VisorQuotaBannerModel QuotaBanner(string label, string value)
        {
            VisorQuotaBannerModel model = Model();
            model.SetNewQuota(label, value);
            model.Step(Shown, false, true, 0f);
            return model;
        }

        // One frame of the attachment's mirror over a shown new quota page with the met stamp up.
        private static void Mirror(VisorQuotaBannerModel model, string value, string bonus, float now)
        {
            model.SetMet(true);
            model.SetNewQuota(QuotaLabel, value);
            model.SetOvertime(bonus);
            model.Step(Shown, false, true, now);
        }

        internal static float X(float design) => design / 0.922f;

        internal static float Y(float design) => (design - 12.5f) / 0.9846f;

        // A text's width at the measured advance: n letters at the cap and n - 1 letter gaps, both given in design px; 0 when empty.
        internal static float Width(string text, float capDesign, float gapDesign) =>
            text.Length == 0 ? 0f : text.Length * Advance * (capDesign / 0.9846f) + (text.Length - 1) * X(gapDesign);

        internal static bool Near(float value, float expected, float tolerance = Px) => Math.Abs(value - expected) <= tolerance;

        private static bool Blank(VisorQuotaBannerModel model, int index) => model.Layout.Text(index).Text.Length == 0;

        internal static bool Text(VisorQuotaText text, string expected, float x, float y, float width, VisorQuotaInk ink) =>
            text.Text == expected && Near(text.X, x) && Near(text.Y, y) && Near(text.Width, width) && text.Ink == ink;

        internal static bool Rule(VisorQuotaRule rule, float x0, float x1, float y, VisorQuotaInk ink) =>
            Near(rule.X0, x0) && Near(rule.X1, x1) && Near(rule.Y, y) && rule.Ink == ink;

        private static string Describe(VisorQuotaBannerModel model) =>
            model.Kind + " alpha " + model.Alpha.ToString("F3") + Describe(model.Layout);

        /// <summary>A layout's texts, rules and triangle for a failing row's message.</summary>
        internal static string Describe(VisorQuotaLayout layout)
        {
            var text = new StringBuilder();
            for (int i = 0; i < layout.TextCount; i++)
            {
                VisorQuotaText line = layout.Text(i);
                if (line.Text.Length > 0)
                    text.Append($"; '{line.Text}' at {line.X:F2},{line.Y:F2} width {line.Width:F2} {line.Ink}");
            }

            for (int i = 0; i < layout.RuleCount; i++)
            {
                VisorQuotaRule rule = layout.Rule(i);
                text.Append($"; rule {rule.X0:F2}..{rule.X1:F2} on {rule.Y:F2} {rule.Ink}");
            }

            if (layout.Triangle)
                text.Append($"; triangle at {layout.TriangleX:F2},{layout.TriangleY:F2}");
            return text.ToString();
        }
    }
}
