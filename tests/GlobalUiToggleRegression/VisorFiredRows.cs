using System;
using Y4NGZUI.Themes.Immersive;
using static GlobalUiToggleRegression.VisorQuotaBannerRows;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// The frame fired screen's engine-free rules (<see cref="VisorFiredModel"/>): what vanilla's fired title and body become and
    /// where they sit on the flat page, the box on the glass, and the screen's life beside the stock screen. Expected sizes are the
    /// approved picture's design px, converted as <see cref="VisorQuotaBannerRows"/> does.
    /// </summary>
    internal static class VisorFiredRows
    {
        private const string Title = "YOU ARE FIRED.";
        private const string Reason = "You did not meet the profit quota in time";
        private const string Stats = "Days on the job: 12\nScrap value collected: 2140\nDeaths: 3\nSteps taken: 18422";
        private const string Body = Reason + "\n\n" + Stats; // the source's body: the reason, a blank line, vanilla's stats text
        private const string Heading = "YOU ARE FIRED", ReasonLine = "YOU DID NOT MEET THE PROFIT QUOTA IN TIME";
        private const VisorQuotaInk Ink = VisorQuotaInk.Frame, Warn = VisorQuotaInk.Warning;
        private const int TitleSlot = VisorFiredModel.Title, ReasonSlot = VisorFiredModel.Reason;

        private static readonly string[][] PictureRows =
        {
            new[] { "DAYS ON THE JOB", "12" },
            new[] { "SCRAP VALUE COLLECTED", "$2140" },
            new[] { "DEATHS", "3" },
            new[] { "STEPS TAKEN", "18422" },
        };

        internal static void Run(Action<bool, string> assert)
        {
            VanillaTextsAreThePicture(assert);
            TextsAreReadAsTheSourceSendsThem(assert);
            EveryStatsLineIsShown(assert);
            AnEmptyPartDrawsNothing(assert);
            ScreenFitsThePicturesBox(assert);
            ScreenFollowsTheStockScreen(assert);
            LateAttachShowsAtOnce(assert);
            RoundEndLeavesTheScreen(assert);
            WarningColourIsTheHeadingsOnly(assert);
            IdleScreenNeedsNoStep(assert);
            SteadyScreenAllocatesNothing(assert);
        }

        private static void VanillaTextsAreThePicture(Action<bool, string> assert)
        {
            VisorQuotaLayout layout = Fired(Title, Body).Layout;
            VisorQuotaText title = layout.Text(TitleSlot);
            float width = Width(Heading, 40f, 8f);
            float reach = width / 2f + X(50f);
            bool heading = Text(title, Heading, Centre + X(24f), Y(640f), width, Warn)
                && layout.RuleCount == 2 && Rule(layout.Rule(0), Centre - reach, Centre + reach, Y(572f), Warn)
                && Rule(layout.Rule(1), Centre - reach, Centre + reach, Y(668f), Warn)
                && layout.Triangle && Near(layout.TriangleX, title.X - width / 2f - X(46f));
            bool reason = Text(layout.Text(ReasonSlot), ReasonLine, Centre, Y(712f), Width(ReasonLine, 12.5f, 5f), Ink)
                && Near(layout.Text(ReasonSlot).Level, 0.6f);
            bool rows = layout.TextCount == VisorFiredModel.FirstStat + 2 * PictureRows.Length;
            for (int i = 0; i < PictureRows.Length; i++)
                rows &= Row(layout, i, PictureRows[i][0], PictureRows[i][1]);
            assert(heading && reason && rows,
                "RE-F1: vanilla's fired screen is the picture: YOU ARE FIRED (cap 40, gap 8) in the warning colour 24 right of the centre "
                + "on design y 640 between warning rules at 572 and 668 reaching 50 past it, the triangle 46 left of it, the reason "
                + "(cap 12.5, gap 5, level 0.6) centred on 712, and a row per stats line on 760, 788, 816 and 844: its label (cap 12.5, "
                + "gap 4, level 0.6) and value (cap 16, gap 1, level 1) 14 apart and centred together, the scrap value as $2140 "
                + $"(heading {heading}, reason {reason}, rows {rows};{Describe(layout)}).");
        }

        private static void TextsAreReadAsTheSourceSendsThem(Action<bool, string> assert)
        {
            bool dollar = Stat("Scrap value collected: 2140") == "SCRAP VALUE COLLECTED|$2140"
                && Stat("Scrap value collected: $2140") == "SCRAP VALUE COLLECTED|$2140"
                && Stat("Scrap value collected:") == "SCRAP VALUE COLLECTED|" && Stat("Deaths: 3") == "DEATHS|3";
            bool split = Stat("  steps taken :  18422 ") == "STEPS TAKEN|18422" && Stat("Time: 10:45") == "TIME|10:45";
            bool title = Fired("You are fired!", Body).Layout.Text(TitleSlot).Text == Heading
                && Fired(" YOU ARE FIRED. ", Body).Layout.Text(TitleSlot).Text == Heading;
            VisorFiredModel wrapped = Fired(Title, "You did not meet\r\nthe profit quota in time\r\n\r\nDays on the job: 12\r\nDeaths: 3\r\n");
            bool lines = wrapped.Layout.Text(ReasonSlot).Text == ReasonLine && wrapped.StatCount == 2
                && wrapped.Layout.Text(VisorFiredModel.FirstStat + 2).Text == "DEATHS";
            VisorFiredModel statsAlone = Fired(Title, Stats);
            VisorFiredModel reasonAlone = Fired(Title, Reason);
            bool alone = statsAlone.StatCount == 4 && statsAlone.Layout.Text(ReasonSlot).Text.Length == 0
                && reasonAlone.StatCount == 0 && reasonAlone.Layout.Text(ReasonSlot).Text == ReasonLine;
            assert(dollar && split && title && lines && alone,
                "RE-F2: a stats line splits at its first ':' into an upper-case label and a trimmed value, a scrap value takes a '$' "
                + "unless it has one; the title drops its closing '.' or '!'; a reason wrapped over lines is one line, CR LF read as LF; "
                + "the source's stats sent alone (an empty reason) are rows and a reason sent alone is the reason "
                + $"(dollar {dollar}, split {split}, title {title}, lines {lines}, alone {alone}).");
        }

        private static void EveryStatsLineIsShown(Action<bool, string> assert)
        {
            VisorFiredModel model = Fired(Title, Body + "\nBodies recovered: 2\nBetter luck next time");
            VisorQuotaLayout layout = model.Layout;
            bool rows = model.StatCount == 6 && layout.TextCount == VisorFiredModel.FirstStat + 12;
            for (int i = 0; i < PictureRows.Length; i++)
                rows &= Row(layout, i, PictureRows[i][0], PictureRows[i][1]);
            bool fifth = Row(layout, 4, "BODIES RECOVERED", "2");
            bool alone = Row(layout, 5, "BETTER LUCK NEXT TIME", string.Empty);
            assert(rows && fifth && alone,
                "RE-F3: every stats line the source sends is drawn at the picture's pitch: a fifth row on design y 872, and a line with "
                + $"no ':' as its label alone, centred, on 900 (rows {rows}, fifth {fifth}, alone {alone};{Describe(layout)}).");
        }

        private static void AnEmptyPartDrawsNothing(Action<bool, string> assert)
        {
            VisorQuotaLayout noTitle = Fired(null, Body).Layout;
            bool untitled = noTitle.Text(TitleSlot).Text.Length == 0 && noTitle.RuleCount == 0 && !noTitle.Triangle
                && noTitle.Text(ReasonSlot).Text == ReasonLine && Row(noTitle, 3, "STEPS TAKEN", "18422");
            VisorFiredModel noBody = Fired(Title, string.Empty);
            bool bodiless = noBody.Layout.Text(TitleSlot).Text == Heading && noBody.Layout.RuleCount == 2 && noBody.Layout.Triangle
                && noBody.Layout.Text(ReasonSlot).Text.Length == 0 && noBody.StatCount == 0
                && noBody.Layout.TextCount == VisorFiredModel.FirstStat;
            VisorQuotaLayout nothing = Fired(null, null).Layout;
            VisorQuotaBox box = nothing.Box;
            bool empty = nothing.Text(TitleSlot).Text.Length == 0 && nothing.Text(ReasonSlot).Text.Length == 0 && nothing.RuleCount == 0
                && !nothing.Triangle && box.Left == 0f && box.Top == 0f && box.Right == 0f && box.Bottom == 0f;
            assert(untitled && bodiless && empty,
                "RE-F4: an empty title draws no heading, rules or triangle and keeps the reason and rows; an empty body draws the "
                + $"heading alone; neither draws nothing (untitled {untitled}, bodiless {bodiless}, empty {empty}).");
        }

        private static void ScreenFitsThePicturesBox(Action<bool, string> assert)
        {
            VisorQuotaLayout four = Fired(Title, Body).Layout;
            VisorQuotaBox box = four.Box, cover = four.Cover;
            bool inside = box.Left >= 946f - BoxMargin && box.Right <= 1613f + BoxMargin && box.Top >= 561f - BoxMargin
                && box.Bottom <= 848f + BoxMargin;
            bool fills = box.Left <= 946f + BoxMargin && box.Right >= 1613f - BoxMargin && box.Top <= 561f + BoxMargin
                && box.Bottom >= Y(844f) - Px;
            bool covered = cover.Left < box.Left && cover.Top < box.Top && cover.Right > box.Right && cover.Bottom > box.Bottom;
            VisorQuotaBox five = Fired(Title, Body + "\nBodies recovered: 2").Layout.Box;
            float growth = five.Bottom - box.Bottom;
            bool grows = Near(growth, Y(872f) - Y(844f), 1.5f) && five.Left == box.Left && five.Right == box.Right && five.Top == box.Top;
            assert(inside && fills && covered && grows,
                $"RE-F5: the fired screen on the glass fills the picture's box 946..1613 x 561..848 within {BoxMargin} px (its bottom is "
                + "the last row's baseline, no descent), the light covers it with a margin, and a fifth stats line grows it down by one "
                + $"row's pitch, about 28.4 px, and no wider (got {box.Left:F2}..{box.Right:F2} x {box.Top:F2}..{box.Bottom:F2}, cover "
                + $"{cover.Left:F2}..{cover.Right:F2} x {cover.Top:F2}..{cover.Bottom:F2}; five rows {five.Left:F2}..{five.Right:F2} x "
                + $"{five.Top:F2}..{five.Bottom:F2}, growth {growth:F2}).");
        }

        private static void ScreenFollowsTheStockScreen(Action<bool, string> assert)
        {
            VisorFiredModel model = Model();
            VisorQuotaLayout layout = model.Layout;
            model.SetFired(Title, Body);
            float now = 0f;
            model.Step(false, now);
            bool waits = !model.Shown && model.Alpha == 0f && layout.TextCount == 0;
            model.Step(true, now += Step);
            bool appears = model.Shown && model.Alpha == 0f && layout.Text(TitleSlot).Text == Heading;
            model.Step(true, now += 0.075f);
            bool half = Near(model.Alpha, 0.5f, 0.001f);
            model.Step(true, now += 0.075f);
            bool full = Near(model.Alpha, 1f, 0.0001f);
            int version = layout.Version;
            for (int i = 0; i < 600; i++)
                model.Step(true, now += Step);
            bool still = layout.Version == version && model.Alpha == 1f;
            model.Step(false, now += 0.2f);
            bool fading = Near(model.Alpha, 0.5f, 0.001f) && layout.Version == version && layout.Text(TitleSlot).Text == Heading
                && model.StatCount == 4;
            model.Step(false, now += 0.25f);
            bool gone = !model.Shown && model.Alpha == 0f && layout.TextCount == 0 && layout.RuleCount == 0 && !layout.Triangle;
            model.Step(true, now += Step);
            bool again = model.Shown && model.Alpha == 0f && layout.Text(TitleSlot).Text == Heading;
            assert(waits && appears && half && full && still && fading && gone && again,
                "RE-F6: the fired screen shows only while the stock screen does: it fades in over 0.15 s, holds still for as long as the "
                + "stock screen shows, fades out over 0.4 s keeping its content once it goes, and shows again from nothing when it "
                + $"comes back (waits {waits}, appears {appears}, half {half}, full {full}, still {still}, fading {fading}, gone {gone}, "
                + $"again {again}).");
        }

        private static void LateAttachShowsAtOnce(Action<bool, string> assert)
        {
            VisorFiredModel late = Model();
            late.SetFired(Title, Body);
            late.Catch(true, 10f);
            bool atOnce = late.Shown && late.Alpha == 1f && late.Layout.Text(TitleSlot).Text == Heading && late.StatCount == 4;
            VisorFiredModel hidden = Model();
            hidden.SetFired(Title, Body);
            hidden.Catch(false, 10f);
            bool waits = !hidden.Shown && hidden.Alpha == 0f && hidden.Layout.TextCount == 0;
            // The attach catches up before the slot binds the source; the bind catches up again with the texts.
            VisorFiredModel bound = Model();
            bound.Catch(true, 10f);
            bool blankFirst = bound.Shown && bound.Alpha == 1f && bound.Layout.Text(TitleSlot).Text.Length == 0;
            bound.SetFired(Title, Body);
            bool laid = bound.Catch(true, 10f);
            bool texts = laid && bound.Alpha == 1f && bound.Layout.Text(TitleSlot).Text == Heading;
            VisorFiredModel rebuilt = Fired(Title, Body);
            rebuilt.Step(true, 0.075f);
            rebuilt.Catch(true, 5f);
            bool rebuiltFull = rebuilt.Alpha == 1f;
            rebuilt.Step(false, 5f + Step);
            bool noJump = rebuilt.Alpha > 0.9f;
            assert(atOnce && waits && blankFirst && texts && rebuiltFull && noJump,
                "RE-F7: an attach or a rebuild while the stock screen already shows draws the screen at once at full alpha, and the "
                + "source's texts bound right after show in the same call; with the stock screen hidden it waits; the time before the "
                + $"catch-up takes no fade (at once {atOnce}, waits {waits}, blank first {blankFirst}, texts {texts}, rebuilt "
                + $"{rebuiltFull}, no jump {noJump}).");
        }

        private static void RoundEndLeavesTheScreen(Action<bool, string> assert)
        {
            VisorFiredModel fired = Fired(Title, Body);
            var banner = new VisorQuotaBannerModel();
            banner.SetAdvance(Advance);
            banner.SetDaysLeft("0", "Days Left");
            banner.Step(0.65f, true, false, 0f);
            float now = 0f;
            for (int i = 0; i < 120; i++)
                fired.Step(true, now += Step);
            int version = fired.Layout.Version;
            // The ship resets 2 s into the fired screen: the hooks end the banner, and nothing ends the fired screen.
            banner.End();
            for (int i = 0; i < 600; i++)
                fired.Step(true, now += Step);
            bool kept = fired.Shown && fired.Alpha == 1f && fired.Layout.Version == version && fired.Layout.Text(TitleSlot).Text == Heading
                && banner.Kind == VisorQuotaBannerKind.None;
            // The clock is absolute seconds near 12 s, where a float step of 0.4 s can land an ulp short of the 0.4 s fade and
            // leave the alpha a millionth above 0; the next frame ends it.
            fired.Step(false, now += 0.4f);
            float atFade = fired.Alpha;
            fired.Step(false, now += Step);
            bool stockGone = atFade < 1e-5f && !fired.Shown && fired.Alpha == 0f && fired.Layout.TextCount == 0
                && fired.Layout.RuleCount == 0 && !fired.Layout.Triangle;
            assert(kept && stockGone,
                "RE-F8: the round's end, which puts the quota banner down at the ship's reset while the fired screen still shows, "
                + "leaves the fired screen as it is; only the stock screen going takes it down: faded out 0.4 s after it goes and "
                + $"drawn nothing one frame later (kept {kept}, stock gone {stockGone}, alpha at 0.4 s {atFade:G9};{Describe(fired.Layout)}).");
        }

        private static void WarningColourIsTheHeadingsOnly(Action<bool, string> assert)
        {
            VisorQuotaLayout layout = Fired(Title, Body + "\nBetter luck next time").Layout;
            bool texts = true;
            for (int i = 0; i < layout.TextCount; i++)
            {
                VisorQuotaText text = layout.Text(i);
                texts &= text.Ink == (i == TitleSlot ? Warn : Ink);
            }

            bool rules = layout.RuleCount == 2 && layout.Rule(0).Ink == Warn && layout.Rule(1).Ink == Warn;
            assert(texts && rules && layout.Triangle,
                "RE-F9: the warning colour is on the title, its two rules and the triangle only; the reason and every stats row are "
                + $"ink (texts {texts}, rules {rules}, triangle {layout.Triangle};{Describe(layout)}).");
        }

        private static void IdleScreenNeedsNoStep(Action<bool, string> assert)
        {
            VisorFiredModel model = Model();
            model.Step(false, 0f);
            bool idle = model.Idle && !model.Wakes(false) && model.Wakes(true);
            model.SetFired(Title, Body);
            bool woken = model.Wakes(false);
            model.Step(false, Step);
            bool asleep = !model.Wakes(false) && model.Layout.TextCount == 0;
            float now = Step;
            model.Step(true, now += Step);
            bool busy = model.Wakes(false);
            model.Step(false, now += 0.5f);
            bool idleAgain = !model.Shown && !model.Wakes(false);
            assert(idle && woken && asleep && busy && idleAgain,
                "RE-F10: with nothing drawn and the stock screen hidden the ticker's frame is one visibility read and no step; new "
                + "texts wake it for one step that draws nothing, and the screen is idle again once it faded out "
                + $"(idle {idle}, woken {woken}, asleep {asleep}, busy {busy}, idle again {idleAgain}).");
        }

        private static void SteadyScreenAllocatesNothing(Action<bool, string> assert)
        {
            VisorFiredModel model = Model();
            string body = Body + "\nBodies recovered: 2";
            float now = 0f;
            for (int i = 0; i < 60; i++)
            {
                model.SetFired(Title, body);
                model.Step(true, now += Step);
            }

            int version = model.Layout.Version;
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++)
            {
                model.SetFired(Title, body);
                model.Step(true, now += Step);
            }

            long shown = GC.GetAllocatedBytesForCurrentThread() - before;
            model.SetFired(Title, new string(body.ToCharArray()));
            model.Step(true, now += Step);
            bool equal = model.Layout.Version == version;
            model.Step(false, now += 0.5f);
            before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++)
                model.Step(false, now += Step);
            long hidden = GC.GetAllocatedBytesForCurrentThread() - before;
            assert(shown == 0L && hidden == 0L && equal,
                "RE-F11: a steady fired screen read from the source and stepped each frame allocates nothing and lays out nothing, an "
                + $"equal text read again changes nothing, and a hidden one allocates nothing (got {shown} bytes shown and {hidden} "
                + $"hidden over 1000 frames, equal {equal}).");
        }

        private static VisorFiredModel Model()
        {
            var model = new VisorFiredModel();
            model.SetAdvance(Advance);
            return model;
        }

        // A model with the source's texts, stepped once with the stock screen shown.
        private static VisorFiredModel Fired(string title, string body)
        {
            VisorFiredModel model = Model();
            model.SetFired(title, body);
            model.Step(true, 0f);
            return model;
        }

        // The one stats row a stats line becomes, as label|value.
        private static string Stat(string line)
        {
            VisorQuotaLayout layout = Fired(Title, Reason + "\n\n" + line).Layout;
            return layout.Text(VisorFiredModel.FirstStat).Text + "|" + layout.Text(VisorFiredModel.FirstStat + 1).Text;
        }

        // Stats row i: its label (cap 12.5, gap 4, level 0.6) and value (cap 16, gap 1, level 1) 14 apart, centred together on
        // design y 760 + 28 i.
        private static bool Row(VisorQuotaLayout layout, int i, string label, string value)
        {
            VisorQuotaText left = layout.Text(VisorFiredModel.FirstStat + 2 * i), right = layout.Text(VisorFiredModel.FirstStat + 2 * i + 1);
            float labelWidth = Width(label, 12.5f, 4f), valueWidth = Width(value, 16f, 1f);
            float gap = labelWidth > 0f && valueWidth > 0f ? X(14f) : 0f;
            float start = Centre - (labelWidth + gap + valueWidth) / 2f;
            float y = Y(760f + 28f * i);
            return Text(left, label, start + labelWidth / 2f, y, labelWidth, Ink)
                && Text(right, value, start + labelWidth + gap + valueWidth / 2f, y, valueWidth, Ink)
                && Near(left.Cap, 12.5f / 0.9846f) && Near(right.Cap, 16f / 0.9846f) && Near(left.Level, 0.6f) && Near(right.Level, 1f);
        }
    }
}
