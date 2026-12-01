using System;
using System.Collections.Generic;
using System.Globalization;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;
using Y4NGZUI.Themes.Immersive;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// The frame's two lower-right text lines: where the pickup and the warning line stand on the chin line, the arch of
    /// their baselines, their sizes and fades, the pickup's texts, the warning line's one-message rules driven by a real
    /// notification queue, the replay's entry hook and the hologram hide set the pickup keeps. Every number is a figure of
    /// the approved pictures (design px over 0.9220), pinned as a literal.
    /// </summary>
    internal static class VisorNoticeRows
    {
        private const float Place = 0.5f; // a place the pictures fix to a pixel or so, frame px
        private const float Arch = 2.0f; // the chin's drop at a text's end, which the picture measures to a pixel or two
        private const float Coarse = 1e-3f; // an alpha or a size
        private const float Tight = 0.01f; // a sum of frame px near 2500, where a float is good to a few 1e-4
        private const float Step = 0.05f; // the rig's frame, seconds

        internal static void Run(Action<bool, string> assert)
        {
            PickupPlace(assert);
            PickupSizes(assert);
            PickupClock(assert);
            PickupTexts(assert);
            PickupBounds(assert);
            WarningPlace(assert);
            WarningFades(assert);
            ArchOfTheLines(assert);
            LabelLean(assert);
            LookByTier(assert);
            TextRule(assert);
            Ranks(assert);
            Replacing(assert);
            Waiting(assert);
            Refreshing(assert);
            Clocks(assert);
            StatusReturns(assert);
            Vanished(assert);
            EntryHook(assert);
            ForcedOff(assert);
            StatusesTakeTurns(assert);
            NothingShowsTwice(assert);
            GiveWayCancelled(assert);
            StatusLevel(assert);
        }

        // NL-P1: the value, a gap and the name are one line centred on the frame's centre, 186 px above the chin line there.
        private static void PickupPlace(Action<bool, string> assert)
        {
            VisorFrameNoticeModel.PickupPlace(48.97f, 150.11f, out float valueLeft, out float nameLeft);
            assert(Near(valueLeft, 1172.29f, Place) && Near(nameLeft, 1237.60f, Place),
                "NL-P1 place: a value 48.97 px wide and a name 150.11 px wide (the picture's +42 LARGE AXLE) must start at x 1172.29 and 1237.60 (0.5 px); got "
                + F(valueLeft) + " and " + F(nameLeft) + ".");
            assert(Near(nameLeft - (valueLeft + 48.97f), 16.34f, Tight) && Near((valueLeft + nameLeft + 150.11f) / 2f, 1280f, Tight),
                "NL-P1 gap: the name must start 16.34 px after the value's measured width ends, which is X8's 21.18 screen px between the ink of the last digit and the first letter (the game showed 26.90 and 26.31 at 22 px, r1-62-day-pickup-hold-a and r1-73-day-tip-pickup-10), and the whole line must be centred on x 1280; got a gap of "
                + F(nameLeft - (valueLeft + 48.97f)) + " and a centre of " + F((valueLeft + nameLeft + 150.11f) / 2f) + ".");

            VisorFrameNoticeModel.PickupPlace(0f, 200f, out _, out float aloneLeft);
            VisorFrameNoticeModel.PickupPlace(100f, 0f, out float onlyValue, out _);
            assert(Near(aloneLeft, 1180f, Coarse) && Near(onlyValue, 1230f, Coarse),
                "NL-P1 alone: a name with no value, or a value with no name, must be centred alone with no gap; got " + F(aloneLeft) + " and " + F(onlyValue) + ".");

            // A value width that is negative (TMP's bounds of a text with no ink) or NaN places the name as an empty value does.
            VisorFrameNoticeModel.PickupPlace(-4.2949673E+09f, 120f, out float negValueLeft, out float negNameLeft);
            VisorFrameNoticeModel.PickupPlace(float.NaN, 120f, out float nanValueLeft, out float nanNameLeft);
            VisorFrameNoticeModel.PickupPlace(0f, 120f, out float emptyValueLeft, out float emptyNameLeft);
            assert(negNameLeft == emptyNameLeft && nanNameLeft == emptyNameLeft && negValueLeft == emptyValueLeft && nanValueLeft == emptyValueLeft
                && Near(emptyNameLeft, VisorFrameLayout.CentreX - 60f, Tight),
                "NL-P1 no ink: a value width of -4.29e9 or NaN must place a 120 px name as a value of 0 does, centred at x "
                + F(VisorFrameLayout.CentreX - 60f) + "; got " + F(negNameLeft) + " and " + F(nanNameLeft) + " against " + F(emptyNameLeft) + ".");

            VisorFrameNoticeModel.PickupPlace(30f, 120f, out float shortValueLeft, out float shortNameLeft);
            float shortSum = 30f + VisorFrameNoticeModel.PickupGap + 120f;
            assert(Near(shortValueLeft, VisorFrameLayout.CentreX - shortSum / 2f, Tight) && Near(shortNameLeft, shortValueLeft + 30f + VisorFrameNoticeModel.PickupGap, Tight),
                "NL-P1 value and name: a 30 px value and a 120 px name must keep the value, the gap and the name centred on x "
                + F(VisorFrameLayout.CentreX) + "; got " + F(shortValueLeft) + " and " + F(shortNameLeft) + ".");

            float baseline = VisorFrameNoticeModel.Baseline(1280f, VisorFrameNoticeModel.PickupAboveChin);
            assert(Near(baseline, 1117.57f, Place) && Near(VisorFrameRim.ChinY(1280f) - baseline, 186f, Coarse),
                "NL-P1 baseline: the line's baseline must stand 186 px above the chin line at x 1280, at y 1117.57 (0.5 px); got " + F(baseline) + ".");
        }

        // NL-P2: the value is 20.31 px tall at full level, the name 16.25 px at 0.92, spread by 1.63 px a letter.
        private static void PickupSizes(Action<bool, string> assert)
        {
            assert(Near(VisorFrameNoticeModel.PickupValueCap, 20.31f, Coarse) && Near(VisorFrameNoticeModel.PickupNameCap, 16.25f, Coarse)
                && Near(VisorFrameNoticeModel.PickupValueLevel, 1f, Coarse) && Near(VisorFrameNoticeModel.PickupNameLevel, 0.92f, Coarse),
                "NL-P2 size: the value must be cap 20.31 (the picture's 20 design px, the sheet's 21) at level 1 and the name cap 16.25 (16, the sheet's 17) at level 0.92.");
            assert(Near(VisorFrameNoticeModel.PickupNameSpacing, 1.63f, 0.01f) && Near(VisorFrameNoticeModel.PickupGap, 16.34f, Coarse),
                "NL-P2 spacing: the name must be spaced by 1.63 px a letter and the gap before it 16.34 px (X8's visible gap 21.18 screen px; the game showed 26.90 and 26.31 in r1-62-day-pickup-hold-a and r1-73-day-tip-pickup-10 with the gap at 22); got "
                + F(VisorFrameNoticeModel.PickupNameSpacing) + " and " + F(VisorFrameNoticeModel.PickupGap) + ".");
        }

        // NL-P3: fades in over 0.12 s rising 8.13 px to its place over 0.2 s, holds to 3 s, fades out over 0.4 s; a new popup starts it again.
        private static void PickupClock(Action<bool, string> assert)
        {
            float[] ages = { -1f, 0f, 0.06f, 0.12f, 1f, 3f, 3.2f, 3.4f, 9f };
            float[] alphas = { 0f, 0f, 0.5f, 1f, 1f, 1f, 0.5f, 0f, 0f };
            bool fades = true;
            for (int i = 0; i < ages.Length; i++)
                fades &= Near(VisorFrameNoticeModel.PickupAlpha(ages[i]), alphas[i], Coarse);
            assert(fades,
                "NL-P3 alpha: the line must be 0 at 0 s, 0.5 at 0.06 s, 1 from 0.12 s to 3 s, 0.5 at 3.2 s and 0 at 3.4 s; got "
                + F(VisorFrameNoticeModel.PickupAlpha(0.06f)) + ", " + F(VisorFrameNoticeModel.PickupAlpha(3f)) + ", " + F(VisorFrameNoticeModel.PickupAlpha(3.2f))
                + " and " + F(VisorFrameNoticeModel.PickupAlpha(3.4f)) + ".");

            assert(Near(VisorFrameNoticeModel.PickupRise(0f), 8.13f, Coarse) && Near(VisorFrameNoticeModel.PickupRise(0.1f), 1.02f, 0.01f)
                && Near(VisorFrameNoticeModel.PickupRise(0.2f), 0f, Coarse) && Near(VisorFrameNoticeModel.PickupRise(2f), 0f, Coarse),
                "NL-P3 rise: the line must stand 8.13 px under its place at 0 s, 1.02 px at 0.1 s (cubic ease-out) and at rest from 0.2 s; got "
                + F(VisorFrameNoticeModel.PickupRise(0f)) + ", " + F(VisorFrameNoticeModel.PickupRise(0.1f)) + " and " + F(VisorFrameNoticeModel.PickupRise(0.2f)) + ".");

            assert(!VisorFrameNoticeModel.PickupDone(0f) && !VisorFrameNoticeModel.PickupDone(3.39f) && VisorFrameNoticeModel.PickupDone(3.41f),
                "NL-P3 done: the line must be gone at 3.4 s and not before.");

            var line = new VisorPickupLine();
            bool idle = !line.Active && line.Alpha(1f) == 0f && line.Done(1f);
            line.Show("Value: $42", "Large axle collected!", 0f);
            bool first = Near(line.Alpha(2f), 1f, Coarse) && line.Value == "+42" && line.Name == "LARGE AXLE";
            line.Show("Value: $7", "Cog collected!", 2f);
            bool second = Near(line.Alpha(2.06f), 0.5f, Coarse) && Near(line.Rise(2.1f), 1.02f, 0.01f) && line.Value == "+7" && line.Name == "COG";
            bool outlives = Near(line.Alpha(5f), 1f, Coarse) && !line.Done(5.39f) && line.Done(5.41f);
            line.Clear();
            assert(idle && first && second && outlives && Near(line.Alpha(2.06f), 0f, Coarse) && line.Done(2.06f),
                "NL-P3 restart: a popup at 2 s must replace the texts and fade in again from 2 s, hold past the first popup's 3.4 s and be gone at 5.4 s (idle "
                + idle + ", first " + first + ", second " + second + ", outlives " + outlives + ").");

            var late = new VisorPickupLine();
            late.Show("Value: $42", "Large axle collected!", 0f);
            bool dying = Near(late.Alpha(3.2f), 0.5f, Coarse);
            late.Show("Value: $7", "Cog collected!", 3.2f);
            bool again = Near(late.Alpha(3.2f), 0f, Coarse) && Near(late.Alpha(3.26f), 0.5f, Coarse) && Near(late.Rise(3.2f), 8.13f, Coarse)
                && Near(late.Rise(3.3f), 1.02f, 0.01f) && Near(late.Alpha(4.5f), 1f, Coarse) && !late.Done(6.5f) && late.Done(6.61f);
            assert(dying && again,
                "NL-P3 fade-out: a popup arriving at 3.2 s, while the first fades out at 0.5, must start from alpha 0 and 8.13 px low, be 0.5 at 3.26 s, 1.02 px low at 3.3 s, full at 4.5 s and gone only at 6.6 s (dying "
                + dying + ", again " + again + ").");
        }

        // NL-P4: the stock 'Value: $42' reads '+42' and the stock 'Large axle collected!' reads 'LARGE AXLE'.
        private static void PickupTexts(Action<bool, string> assert)
        {
            assert(VisorFrameNoticeModel.ValueText("Value: $42") == "+42" && VisorFrameNoticeModel.ValueText("Value: $1,234") == "+1234"
                && VisorFrameNoticeModel.ValueText(string.Empty) == string.Empty && VisorFrameNoticeModel.ValueText(null) == string.Empty
                && VisorFrameNoticeModel.ValueText("Value: ???") == string.Empty,
                "NL-P4 value: the stock 'Value: $N' text must read '+N' (digits only) and no digits must read nothing; got " + VisorFrameNoticeModel.ValueText("Value: $42") + ".");

            assert(VisorFrameNoticeModel.NameText("Large axle collected!") == "LARGE AXLE" && VisorFrameNoticeModel.NameText("Airhorn collected!") == "AIRHORN"
                && VisorFrameNoticeModel.NameText("Whistle") == "WHISTLE" && VisorFrameNoticeModel.NameText(null) == string.Empty
                && VisorFrameNoticeModel.NameText(string.Empty) == string.Empty,
                "NL-P4 name: the stock 'X collected!' header must read 'X' in capitals, other text must only be capitalised and no text must read nothing; got "
                + VisorFrameNoticeModel.NameText("Large axle collected!") + ".");
        }

        // NL-P5: a popup with no value, no name, neither, a four-digit value, a 17-letter name or a non-ASCII name still reads and places sensibly.
        private static void PickupBounds(Action<bool, string> assert)
        {
            var line = new VisorPickupLine();
            line.Show(string.Empty, "Large axle collected!", 0f);
            bool noValue = line.Active && line.Value == string.Empty && line.Name == "LARGE AXLE";
            line.Show("Value: $42", null, 0f);
            bool noName = line.Active && line.Value == "+42" && line.Name == string.Empty;
            line.Show(string.Empty, string.Empty, 0f);
            bool neither = !line.Active && line.Alpha(1f) == 0f && line.Done(1f);
            line.Show("Value: $1,234", "Abcdefghijklmnopq collected!", 0f);
            bool wide = line.Value == "+1234" && line.Name == "ABCDEFGHIJKLMNOPQ";
            line.Show("Value: $5", "\u00e9clair collected!", 0f);
            bool latin = line.Name == "\u00c9CLAIR";
            assert(noValue && noName && neither && wide && latin,
                "NL-P5 bounds: no value must leave the name alone, no name the value alone, neither no line at all, '$1,234' must read +1234, a 17-letter name must stay whole and 'éclair' must read 'ÉCLAIR' (no value "
                + noValue + ", no name " + noName + ", neither " + neither + ", wide " + wide + ", latin " + latin + ").");

            VisorFrameNoticeModel.PickupPlace(70f, 330f, out float valueLeft, out float nameLeft);
            assert(Near((valueLeft + nameLeft + 330f) / 2f, 1280f, Tight) && Near(nameLeft, valueLeft + 86.34f, Tight),
                "NL-P5 wide: a 70 px value over a 330 px name must stay centred on x 1280 with the 16.34 px gap; got " + F(valueLeft) + " and " + F(nameLeft) + ".");
        }

        // NL-W1: a triangle and its text are one group centred on x 1280, 227 px above the chin line there and 41 px above the pickup line.
        private static void WarningPlace(Action<bool, string> assert)
        {
            const float Ink = 260.53f; // the picture's text
            float origin = VisorFrameNoticeModel.WarningOrigin(Ink);
            float textLeft = VisorFrameNoticeModel.WarningTextLeft(Ink, true);
            assert(Near(origin, 1142.68f, Place) && Near(textLeft, 1167.23f, Place),
                "NL-W1 place: a text 260.53 px wide must put the triangle's origin at x 1142.68 and the text at 1167.23 (0.5 px); got " + F(origin) + " and " + F(textLeft) + ".");
            assert(Near(textLeft - origin, 24.55f, Tight) && Near((origin - 11.93f + textLeft + Ink + 1.5f) / 2f, 1280f, Tight),
                "NL-W1 group: the text's ink must start 24.55 px right of the origin (X8's pen start 24.05 screen px right of the triangle's middle against 25.73 in the game, r1-81-underwater-godoff-08) and the group, from 11.93 px left of the origin to 1.5 px past the ink, must be centred on x 1280; got "
                + F(textLeft - origin) + " and a centre of " + F((origin - 11.93f + textLeft + Ink + 1.5f) / 2f) + ".");
            assert(Near(VisorFrameNoticeModel.WarningTextLeft(200f, false), 1180f, Coarse),
                "NL-W1 alone: a text with no triangle must be centred alone, a 200 px text at x 1180; got " + F(VisorFrameNoticeModel.WarningTextLeft(200f, false)) + ".");

            float baseline = VisorFrameNoticeModel.Baseline(1280f, VisorFrameNoticeModel.WarningAboveChin);
            assert(Near(baseline, 1076.57f, Place) && Near(VisorFrameNoticeModel.Baseline(1280f, VisorFrameNoticeModel.PickupAboveChin) - baseline, 41f, Coarse),
                "NL-W1 baseline: the warning line must stand 227 px above the chin line at x 1280 (y 1076.57, 0.5 px) and 41 px above the pickup line, as X8's 41.34 screen px (the game showed 40.34 in r1-73-day-tip-pickup-10, with the line 226 above the chin and 0.9 to 1.05 screen px low in r1-81, r1-30 and r1-71); got "
                + F(baseline) + ".");

            float triangleY = VisorFrameNoticeModel.WarningTriangleY(origin);
            assert(Near(triangleY, 1082.33f, Place) && Near(triangleY - VisorFrameNoticeModel.Baseline(origin, VisorFrameNoticeModel.WarningAboveChin), 0.26f, 0.01f),
                "NL-W1 triangle: the triangle's origin must stand at y 1082.33 (0.5 px), 0.26 px below the baseline under it, so that its middle is 7.33 screen px above the baseline as in X8 (the game showed 15.89 in r1-81-underwater-godoff-08 with the origin 8.13 px above it); got "
                + F(triangleY) + ".");

            assert(Near(VisorFrameNoticeModel.WarningCap, 16.25f, Coarse) && Near(VisorFrameNoticeModel.WarningSpacing, 1.63f, 0.01f),
                "NL-W1 size: the warning text must be cap 16.25 (the picture's 16 design px, the sheet's 17), spaced by 1.63 px a letter.");
        }

        // NL-W2: the warning fades in over 0.15 s and out over 0.4 s.
        private static void WarningFades(Action<bool, string> assert)
        {
            assert(Near(VisorFrameNoticeModel.WarningFadeInAlpha(0f), 0f, Coarse) && Near(VisorFrameNoticeModel.WarningFadeInAlpha(0.075f), 0.5f, Coarse)
                && Near(VisorFrameNoticeModel.WarningFadeInAlpha(0.15f), 1f, Coarse) && Near(VisorFrameNoticeModel.WarningFadeInAlpha(2f), 1f, Coarse),
                "NL-W2 in: the warning must be 0 at 0 s, 0.5 at 0.075 s and 1 from 0.15 s; got " + F(VisorFrameNoticeModel.WarningFadeInAlpha(0.075f)) + ".");
            assert(Near(VisorFrameNoticeModel.WarningFadeOutAlpha(0f), 1f, Coarse) && Near(VisorFrameNoticeModel.WarningFadeOutAlpha(0.2f), 0.5f, Coarse)
                && Near(VisorFrameNoticeModel.WarningFadeOutAlpha(0.4f), 0f, Coarse) && Near(VisorFrameNoticeModel.WarningFadeOutAlpha(2f), 0f, Coarse),
                "NL-W2 out: a hiding warning must be 1 at 0 s, 0.5 at 0.2 s and 0 from 0.4 s; got " + F(VisorFrameNoticeModel.WarningFadeOutAlpha(0.2f)) + ".");
        }

        // NL-C1: each text rides the chin line as one arch: its ends drop away from the centre as the picture's do, and it keeps one gap to the chin along its whole ink.
        // NL-C2: the triangle leans with the chin where it stands.
        private static void ArchOfTheLines(Action<bool, string> assert)
        {
            VisorFrameNoticeModel.PickupPlace(48.97f, 150.11f, out float valueLeft, out float nameLeft);
            VisorLineFit value = VisorLineFit.Of(valueLeft, 48.97f, VisorFrameNoticeModel.PickupAboveChin);
            VisorLineFit name = VisorLineFit.Of(nameLeft, 150.11f, VisorFrameNoticeModel.PickupAboveChin);
            float centre = VisorFrameNoticeModel.Baseline(1280f, VisorFrameNoticeModel.PickupAboveChin);
            float leftDrop = value.YAt(-value.Half) - centre;
            float rightDrop = name.YAt(name.Half) - centre;
            assert(Near(leftDrop, 4.2f, Arch) && Near(rightDrop, 7.4f, Arch),
                "NL-C1 pickup: the pickup line's baseline must stand 4.2 px lower at x 1172.29 and 7.4 px lower at x 1387.71 than at x 1280 (the picture's drops, 2 px; the chin table gives about 3.0 and 8.1); got "
                + F(leftDrop) + " and " + F(rightDrop) + ".");

            const float Ink = 260.53f;
            float textLeft = VisorFrameNoticeModel.WarningTextLeft(Ink, true);
            VisorLineFit warning = VisorLineFit.Of(textLeft, Ink, VisorFrameNoticeModel.WarningAboveChin);
            float warningCentre = VisorFrameNoticeModel.Baseline(1280f, VisorFrameNoticeModel.WarningAboveChin);
            float warningDrop = warning.YAt(warning.Half) - warningCentre;
            assert(Near(warningDrop, 12.4f, Arch) && warning.Bend > 0f,
                "NL-C1 warning: the warning line's baseline must stand 12.4 px lower at x 1427.76 than at x 1280 (the picture's drop, 2 px; the chin table gives about 14.1) and bend with its ends down; got "
                + F(warningDrop) + " and bend " + F(warning.Bend) + ".");

            bool follows = true;
            string worst = string.Empty;
            for (int quarter = 0; quarter <= 4; quarter++)
            {
                float x = textLeft + Ink * quarter / 4f;
                float gap = Math.Abs(warning.YAt(x - warning.X) - VisorFrameNoticeModel.Baseline(x, VisorFrameNoticeModel.WarningAboveChin));
                if (gap > 1f)
                {
                    follows = false;
                    worst = "x " + F(x) + " off by " + F(gap);
                }
            }

            assert(follows,
                "NL-C1 follow: the warning text's baseline must stay within 1 px of the line 227 px above the chin at every quarter of its ink; got " + worst + ".");

            float origin = VisorFrameNoticeModel.WarningOrigin(Ink);
            float slope = VisorFrameNoticeModel.WarningTriangleSlope(origin);
            assert(Near(slope, VisorFrameRim.ChinSlope(origin), 1e-6f) && Near(slope, -0.124f, 0.05f),
                "NL-C2 triangle: the triangle's shear must be the chin line's slope at its origin and within 0.05 of the picture's -0.124 (the frame's table gives about -0.09); got " + F(slope) + ".");
        }

        // NL-B1: a label's bend adds bend * dx * dx to its lean; with no bend the lean is exactly shear * dx.
        private static void LabelLean(Action<bool, string> assert)
        {
            float[] shears = { -0.124f, 0f, 0.0878f, 1.5f };
            float[] dxs = { -130f, -0.5f, 0f, 7.25f, 130f };
            bool exact = true;
            foreach (float shear in shears)
            {
                foreach (float dx in dxs)
                    exact &= VisorLabelLean.Offset(dx, shear, 0f) == shear * dx;
            }

            assert(exact,
                "NL-B1 straight: with no bend a label's vertex offset must be exactly shear * dx, the lean the frame's other labels already take.");
            assert(Near(VisorLabelLean.Offset(10f, 0f, 0.001f), 0.1f, 1e-6f) && Near(VisorLabelLean.Offset(-10f, 0.5f, 0.001f), -4.9f, 1e-5f) && Near(VisorLabelLean.Offset(0f, 0.5f, 0.001f), 0f, 1e-6f),
                "NL-B1 bent: a bend of 0.001 must add 0.1 px at 10 px from the anchor, leave the anchor alone and add on the left too; got "
                + F(VisorLabelLean.Offset(10f, 0f, 0.001f)) + " and " + F(VisorLabelLean.Offset(-10f, 0.5f, 0.001f)) + ".");
        }

        // NL-L1: the look follows the tier: a warning or a danger has the triangle and full level, an info or a global line neither.
        private static void LookByTier(Action<bool, string> assert)
        {
            assert(!VisorNoticeRules.TriangleFor(NotificationTier.Info) && !VisorNoticeRules.TriangleFor(NotificationTier.Global)
                && VisorNoticeRules.TriangleFor(NotificationTier.Warning) && VisorNoticeRules.TriangleFor(NotificationTier.Danger),
                "NL-L1 triangle: only a warning and a danger line must have the triangle.");
            assert(Near(VisorNoticeRules.LevelFor(NotificationTier.Info), 0.92f, Coarse) && Near(VisorNoticeRules.LevelFor(NotificationTier.Global), 0.92f, Coarse)
                && Near(VisorNoticeRules.LevelFor(NotificationTier.Warning), 1f, Coarse) && Near(VisorNoticeRules.LevelFor(NotificationTier.Danger), 1f, Coarse),
                "NL-L1 level: an info or global line must draw at 0.92 and a warning or danger line at 1.");

            // The layout changes with it: the same text sits centred alone, or right of the triangle.
            float alone = VisorFrameNoticeModel.WarningTextLeft(200f, VisorNoticeRules.TriangleFor(NotificationTier.Info));
            float beside = VisorFrameNoticeModel.WarningTextLeft(200f, VisorNoticeRules.TriangleFor(NotificationTier.Warning));
            assert(Near(alone, 1180f, Coarse) && Near(beside, 1197.49f, 0.05f),
                "NL-L1 layout: a 200 px text must start at x 1180 on an info line and at x 1197.49 beside a warning's triangle (the text starts 24.55 px right of the origin: X8's 24.05 screen px against 25.73 in the game, r1-81-underwater-godoff-08); got " + F(alone) + " and " + F(beside) + ".");
        }

        // NL-L2: the text is one upper-case line: the header, two spaces and the body, the body cut with three dots to fit 720 px; the header never cut.
        private static void TextRule(Action<bool, string> assert)
        {
            assert(Text("Tip header", null) == "TIP HEADER" && Text(null, "first line\nsecond") == "FIRST LINE" && Text(" \n", "x") == "X"
                && Text("\n\n  foo \nbar", null) == "FOO" && Text(null, null) == string.Empty && Text("\u00e9clair", null) == "\u00c9CLAIR"
                && Text("x", "\u00e9clair") == "X  \u00c9CLAIR" && Text("Warn", " \n ") == "WARN",
                "NL-L2 text: the text must be the header's first non-blank line trimmed and upper-cased, the body's first non-blank line with no header, the header alone with a blank body, nothing with neither; got "
                + Text("Tip header", null) + ", " + Text(null, "first line\nsecond") + " and " + Text("Warn", " \n ") + ".");
            assert(Text("Tip header", "body") == "TIP HEADER  BODY" && Text("\n Warn \nignored", "the body\nignored too") == "WARN  THE BODY IGNORED TOO",
                "NL-L2 fit: a header and a body that fit must read as the header, two spaces and the whole body, upper-cased; got " + Text("Tip header", "body") + ".");
            assert(Text("Warn", "a\n  b \r\n\r\n\tc  ") == "WARN  A B C",
                "NL-L2 join: a body's line breaks and whitespace runs must each become one space; got " + Text("Warn", "a\n  b \r\n\r\n\tc  ") + ".");

            string body = string.Concat(System.Linq.Enumerable.Repeat("abcdefghij", 10)); // 100 letters, no space
            string upper = body.ToUpperInvariant();
            string cut = Text("Header", body);
            string oneMore = "HEADER  " + upper.Substring(0, 62) + "...";
            assert(cut == "HEADER  " + upper.Substring(0, 61) + "..." && Width(cut) <= VisorNoticeRules.MaxTextWidth && Width(oneMore) > VisorNoticeRules.MaxTextWidth
                && VisorNoticeRules.MaxTextWidth == 720f && VisorNoticeRules.CutMark == "...",
                "NL-L2 cut: a header and a body wider than 720 px must end in the body cut with three dots, at most 720 px wide, with one more character not fitting (61 of 100 here at 10 px a character); got "
                + cut + ".");
            assert(Text("H", new string('b', 69)) == "H  " + new string('B', 69) && Text("H", new string('b', 70)) == "H  " + new string('B', 66) + "...",
                "NL-L2 edge: a text exactly 720 px wide must show whole and one character more must be cut.");

            string wideHeader = new string('h', 80);
            assert(Text(wideHeader, "body") == new string('H', 80) && Text(new string('h', 67), "bcdefg") == new string('H', 67)
                && Text(new string('h', 66), "bcdefg") == new string('H', 66) + "  B...",
                "NL-L2 header: a header wider than 720 px must show whole with no body and no mark, and so must one with no room for even one body character; one character of room must show it and the mark.");

            string longLine = body.Substring(0, 100);
            assert(Text(null, longLine + "\nsecond") == upper.Substring(0, 69) + "..." && Text(" ", "\n\n  " + longLine) == upper.Substring(0, 69) + "...",
                "NL-L2 bare: a body alone must be its first non-blank line, cut with three dots to 720 px (69 of 100 characters); got " + Text(null, longLine + "\nsecond") + ".");

            string spaced = Text("H", new string('x', 65) + " " + new string('y', 20));
            assert(spaced == "H  " + new string('X', 65) + "..." && !spaced.Contains(" ..."),
                "NL-L2 trim: the whitespace before the cut mark must be trimmed; got " + spaced + ".");
            assert(!VisorNoticeRules.HasText(null, "  ") && !VisorNoticeRules.HasText(" ", "\n") && VisorNoticeRules.HasText(null, "x") && VisorNoticeRules.HasText("x", null),
                "NL-L2 blank: an entry with no text in header or body must not count as text.");
        }

        // NL-L3: one message at a time, by tier first (danger over warning over global over info), whatever the order they came in.
        private static void Ranks(Action<bool, string> assert)
        {
            var rig = new Rig();
            rig.Queue.PostStatus("Top\nbody");
            rig.Queue.Post(NotificationLane.Tip, NotificationTier.Warning, "Mid", "x");
            rig.Queue.Post(NotificationLane.Global, NotificationTier.Global, "Notice", "x");
            rig.Queue.Post(NotificationLane.Tip, NotificationTier.Info, "Low", "x");
            rig.Sync();
            bool danger = rig.Line.Active && rig.Line.Text == "TOP  BODY" && rig.Line.Tier == NotificationTier.Danger;
            rig.RunTo(3f);
            bool warning = rig.Line.Text == "MID  X" && rig.Line.Tier == NotificationTier.Warning && Near(rig.Alpha(), 1f, Coarse);
            rig.RunTo(5f);
            bool holds = rig.Line.Text == "MID  X";
            rig.RunTo(7.5f);
            assert(danger && warning && holds && !rig.Line.Active,
                "NL-L3 rank: a danger status posted first must show before a newer warning, global and info; when it ends the warning must show over the newer global and info, and a waiting one with under a second left must never show (danger "
                + danger + ", warning " + warning + ", holds " + holds + ", empty " + !rig.Line.Active + ").");

            var lower = new Rig();
            lower.Queue.Post(NotificationLane.Global, NotificationTier.Global, "Notice", "x");
            lower.Queue.Post(NotificationLane.Tip, NotificationTier.Info, "Low", "x");
            lower.Sync();
            assert(lower.Line.Text == "NOTICE  X" && lower.Line.Tier == NotificationTier.Global,
                "NL-L3 global: a global notice posted first must show before a newer info tip; got " + lower.Line.Text + ".");
        }

        // NL-L4: a newer entry of at least the shown one's tier replaces it at once, even mid fade-in or mid fade-out, and a replaced tip never comes back.
        private static void Replacing(Action<bool, string> assert)
        {
            var rig = new Rig();
            rig.Queue.Post(NotificationLane.Tip, NotificationTier.Info, "Tip A", "x");
            rig.Sync();
            long a = rig.Line.Sequence;
            rig.RunTo(0.05f);
            rig.Queue.Post(NotificationLane.Tip, NotificationTier.Info, "Tip B", "x");
            rig.Sync();
            bool fadeIn = rig.Line.Sequence != a && rig.Line.Text == "TIP B  X" && Near(rig.Alpha(), 0f, Coarse);
            rig.RunTo(1.9f);
            rig.Queue.Post(NotificationLane.Tip, NotificationTier.Info, "Tip A", "x"); // within the dedupe window: A's expiry grows, B still shows
            rig.Sync();
            bool stays = rig.Line.Text == "TIP B  X";
            rig.RunTo(7.5f);
            bool aAlive = false;
            for (int i = 0; i < rig.Queue.VisibleCount(NotificationLane.Tip); i++)
                aAlive |= rig.Queue.GetVisible(NotificationLane.Tip, i).Sequence == a;
            assert(fadeIn && stays && aAlive && !rig.Line.Active,
                "NL-L4 replace: a newer info tip arriving at 0.05 s must replace the shown one at once and restart its fade-in at 0; the replaced tip, still alive in the queue at 7.5 s with over a second left, must not come back (fade-in "
                + fadeIn + ", stays " + stays + ", alive " + aAlive + ", empty " + !rig.Line.Active + ").");

            var late = new Rig();
            late.Queue.Post(NotificationLane.Tip, NotificationTier.Info, "Tip X", "x");
            late.Sync();
            late.RunTo(6.8f);
            float fading = late.Alpha();
            late.Queue.Post(NotificationLane.Tip, NotificationTier.Info, "Tip Y", "x");
            late.Sync();
            assert(fading > 0f && fading < 1f && late.Line.Text == "TIP Y  X" && Near(late.Alpha(), 0f, Coarse),
                "NL-L4 mid fade-out: a tip arriving while the shown one fades out (alpha " + F(fading) + ") must replace it at once with a fresh fade-in; got " + late.Line.Text + " at " + F(late.Alpha()) + ".");
        }

        // NL-L5: a lower entry waits and shows when the shown one gives way, which it does after 3.15 s at full strength.
        private static void Waiting(Action<bool, string> assert)
        {
            var rig = new Rig();
            rig.Queue.Post(NotificationLane.Tip, NotificationTier.Warning, "Warn", "x");
            rig.Sync();
            rig.RunTo(1f);
            rig.Queue.Post(NotificationLane.Tip, NotificationTier.Info, "Low", "x");
            rig.Sync();
            bool waits = rig.Line.Text == "WARN  X";
            rig.RunTo(3.2f);
            bool holds = rig.Line.Text == "WARN  X" && Near(rig.Alpha(), 1f, Coarse);
            rig.RunTo(3.55f);
            float giving = rig.Alpha();
            bool fades = rig.Line.Text == "WARN  X" && giving > 0.3f && giving < 0.6f;
            rig.RunTo(4.2f);
            bool next = rig.Line.Text == "LOW  X" && Near(rig.Alpha(), 1f, Coarse);
            assert(waits && holds && fades && next,
                "NL-L5 give way: a lower tip must wait; the shown warning must hold at full strength until 0.15 + 3.15 s, fade out over 0.4 s from there (alpha " + F(giving)
                + " at 3.55 s) and the tip must show once it is gone (waits " + waits + ", holds " + holds + ", fades " + fades + ", next " + next + ").");
        }

        // NL-L6: a refresh keeps the shown line: no new fade-in, the text not rewritten, the fade-out following the new expiry.
        private static void Refreshing(Action<bool, string> assert)
        {
            var rig = new Rig();
            rig.Queue.Post(NotificationLane.Tip, NotificationTier.Info, "Tip", "x");
            rig.Sync();
            long sequence = rig.Line.Sequence;
            int version = rig.Line.Version;
            rig.RunTo(1f);
            rig.Queue.Post(NotificationLane.Tip, NotificationTier.Info, "Tip", "x");
            rig.RunTo(7f);
            bool kept = rig.Line.Sequence == sequence && rig.Line.Version == version && Near(rig.Alpha(), 1f, Coarse);
            rig.RunTo(7.85f);
            float fading = rig.Alpha();
            assert(kept && fading > 0.4f && fading < 0.6f,
                "NL-L6 refresh: a tip re-posted at 1 s must keep its line (same sequence, version, alpha 1 at 7 s, no new fade-in) and fade out from 7.65 s (its new expiry less 0.4), half gone at 7.85 s; got alpha "
                + F(fading) + " (kept " + kept + ").");

            var status = new Rig();
            status.Queue.PostStatus("Drowning\nGet air");
            status.Sync();
            long statusSequence = status.Line.Sequence;
            int before = status.Line.Version;
            status.RunTo(0.5f);
            status.Queue.PostStatus("Drowning\nGet air now");
            status.Sync();
            bool carried = status.Line.Text == "DROWNING  GET AIR NOW" && status.Line.Sequence == statusSequence && status.Line.Version == before + 1
                && Near(status.Alpha(), 1f, Coarse);
            status.RunTo(1.1f);
            status.Queue.PostStatus("Starving\nEat");
            status.Sync();
            assert(carried && status.Line.Text == "STARVING  EAT" && status.Line.Version > before + 1,
                "NL-L6 status text: a status re-posted with a new body under the same headline must change the text at once (the body follows the headline) in the same line, with no new fade-in, and a new headline must replace it at once; got "
                + status.Line.Text + " (carried " + carried + ").");
        }

        // NL-L7: a status line fades out 2.2 s after its last post, a tip or a notice 0.4 s before its expiry; each is gone a fade later.
        private static void Clocks(Action<bool, string> assert)
        {
            assert(Near(VisorNoticeRules.FadeOutStart(NotificationLane.Status, 3f, 100f), 5.2f, Coarse)
                && Near(VisorNoticeRules.FadeOutStart(NotificationLane.Tip, 3f, 10f), 9.6f, Coarse) && Near(VisorNoticeRules.FadeOutStart(NotificationLane.Global, 3f, 10f), 9.6f, Coarse),
                "NL-L7 rule: a status line must start its fade 2.2 s after its last post (5.2 for a post at 3), a tip or notice 0.4 s before its expiry (9.6 for an expiry at 10).");

            var status = new Rig();
            status.Queue.PostStatus("Drowning\nGet air");
            status.Sync();
            bool lane = status.Line.Lane == NotificationLane.Status && status.Line.Tier == NotificationTier.Danger;
            status.RunTo(2.1f);
            bool holds = Near(status.Alpha(), 1f, Coarse);
            status.RunTo(2.4f);
            float half = status.Alpha();
            status.RunTo(2.7f);
            assert(lane && holds && half > 0.4f && half < 0.6f && !status.Line.Active,
                "NL-L7 status: a status posted at 0 s must hold at full strength to 2.2 s, be half gone at 2.4 s (got " + F(half) + ") and gone by 2.7 s although its entry lives to 4.52 s.");

            var tip = new Rig();
            tip.Queue.Post(NotificationLane.Tip, NotificationTier.Info, "Tip", "x");
            tip.Sync();
            tip.RunTo(6.5f);
            bool tipHolds = Near(tip.Alpha(), 1f, Coarse);
            tip.RunTo(6.85f);
            float tipHalf = tip.Alpha();
            tip.RunTo(7.2f);
            assert(tipHolds && tipHalf > 0.4f && tipHalf < 0.6f && !tip.Line.Active,
                "NL-L7 tip: a tip posted at 0 s (expiry 7.05 s) must hold to 6.65 s, be half gone at 6.85 s (got " + F(tipHalf) + ") and gone by 7.2 s.");
        }

        // NL-L8: a status a newer danger tip replaced comes back after the tip gives way; the tip does not come back.
        private static void StatusReturns(Action<bool, string> assert)
        {
            var rig = new Rig { Keep = "Drowning\nGet air" };
            rig.Queue.PostStatus(rig.Keep);
            rig.Sync();
            long status = rig.Line.Sequence;
            rig.RunTo(1f);
            rig.Queue.Post(NotificationLane.Tip, NotificationTier.Danger, "Cut", "x");
            rig.Sync();
            bool replaced = rig.Line.Text == "CUT  X" && rig.Line.Sequence != status;
            rig.RunTo(2.9f);
            rig.Queue.Post(NotificationLane.Tip, NotificationTier.Danger, "Cut", "x"); // refreshed: it lives well past the give-way
            rig.RunTo(5f);
            bool back = rig.Line.Text == "DROWNING  GET AIR" && rig.Line.Sequence == status && Near(rig.Alpha(), 1f, Coarse);
            rig.RunTo(6f);
            assert(replaced && back && rig.Line.Text == "DROWNING  GET AIR",
                "NL-L8 status returns: a danger status replaced by a newer danger tip must come back once the tip gave way (4.3 s plus its fade) and stay, the tip, still alive with over a second left, not coming back (replaced "
                + replaced + ", back " + back + ", at 6 s " + rig.Line.Text + ").");
        }

        // NL-L10: two statuses that both keep re-posting take turns, each shown after the other gave way, and neither is lost.
        private static void StatusesTakeTurns(Action<bool, string> assert)
        {
            var rig = new Rig { Keep = "Drowning\nGet air", Keep2 = "Starving\nEat" };
            rig.Queue.PostStatus(rig.Keep);
            rig.Queue.PostStatus(rig.Keep2);
            rig.Sync();
            string first = rig.Line.Text;
            rig.RunTo(5f);
            string second = rig.Line.Text;
            rig.RunTo(9f);
            string third = rig.Line.Text;
            rig.RunTo(12.5f);
            string fourth = rig.Line.Text;
            assert(first == "STARVING  EAT" && second == "DROWNING  GET AIR" && third == "STARVING  EAT" && fourth == "DROWNING  GET AIR",
                "NL-L10 turns: of two statuses that both re-post, the newer must show first, the older after its 3.3 s and its fade (at 5 s), the newer again after the older gave way (9 s) and the older again (12.5 s); got "
                + first + ", " + second + ", " + third + " and " + fourth + ".");
        }

        // NL-L11: twenty warning tips replacing each other, while a global notice that one of them replaced stays in its slot, never bring the notice back.
        private static void NothingShowsTwice(Action<bool, string> assert)
        {
            var rig = new Rig();
            rig.Queue.Post(NotificationLane.Global, NotificationTier.Global, "Notice", "x");
            rig.Sync();
            int shows = 1;
            bool shown = true;
            for (int step = 1; step <= 200; step++)
            {
                rig.RunTo(step * Step);
                if (step % 20 == 0)
                    rig.Queue.Post(NotificationLane.Global, NotificationTier.Global, "Notice", "x");
                if (step >= 10 && step <= 48 && step % 2 == 0)
                    rig.Queue.Post(NotificationLane.Tip, NotificationTier.Warning, "Tip " + step, "x");
                rig.Sync();
                bool now = rig.Line.Active && rig.Line.Text == "NOTICE  X";
                if (now && !shown)
                    shows++;
                shown = now;
            }

            assert(shows == 1 && !rig.Line.Active,
                "NL-L11 once: a global notice replaced by a warning tip, with twenty more tips replacing each other after it and the notice kept alive to 10 s, must show once and never come back; it showed " + shows
                + " times and the line is " + (rig.Line.Active ? "showing " + rig.Line.Text : "empty") + " at 10 s.");
        }

        // NL-L12: the shown message gives way only while another still waits: when the waiting one leaves during the fade-out, the shown one stays at full strength.
        private static void GiveWayCancelled(Action<bool, string> assert)
        {
            var rig = new Rig();
            rig.Queue.Post(NotificationLane.Tip, NotificationTier.Warning, "Warn", "x");
            rig.Sync();
            rig.RunTo(1f);
            rig.Queue.Post(NotificationLane.Global, NotificationTier.Global, "Notice", "x");
            rig.Sync();
            rig.RunTo(3.5f);
            float fading = rig.Alpha();
            rig.Queue.ClearLane(NotificationLane.Global);
            rig.Sync();
            bool back = rig.Line.Active && rig.Line.Text == "WARN  X" && Near(rig.Alpha(), 1f, Coarse);
            rig.RunTo(5f);
            bool stays = rig.Line.Active && rig.Line.Text == "WARN  X" && Near(rig.Alpha(), 1f, Coarse);
            rig.RunTo(7.2f);
            assert(fading > 0f && fading < 1f && back && stays && !rig.Line.Active,
                "NL-L12 cancelled: a warning giving way to a global notice from 3.3 s (alpha " + F(fading) + " at 3.5 s) must be at full strength again in the frame the notice leaves, still show at 5 s and end with its own fade-out by 7.2 s (back "
                + back + ", stays " + stays + ", empty " + !rig.Line.Active + ").");
        }

        // NL-L13: a status posted again every frame reaches the glass at a warning tip's level: the same alpha frame by frame, one fade-in, the warning level. The line takes no stock lane alpha.
        private static void StatusLevel(Action<bool, string> assert)
        {
            const string Raw = "Oxygen critically low!";
            var status = new Rig();
            var tip = new Rig();
            status.Queue.PostStatus(Raw);
            status.Sync();
            tip.Queue.Post(NotificationLane.Tip, NotificationTier.Warning, "Halt", "x");
            tip.Sync();
            int version = status.Line.Version;
            bool same = true;
            string worst = string.Empty;
            for (int step = 1; step <= 40; step++)
            {
                status.Queue.PostStatus(Raw);
                status.RunTo(step * Step);
                tip.RunTo(step * Step);
                if (!Near(status.Alpha(), tip.Alpha(), Coarse))
                {
                    same = false;
                    worst = "at step " + step + " status " + F(status.Alpha()) + " and tip " + F(tip.Alpha());
                }
            }

            bool level = status.Line.Tier == NotificationTier.Danger && Near(VisorNoticeRules.LevelFor(status.Line.Tier), VisorNoticeRules.LevelFor(tip.Line.Tier), Coarse)
                && Near(VisorNoticeRules.LevelFor(status.Line.Tier), 1f, Coarse);
            assert(same && level && Near(status.Alpha(), 1f, Coarse) && status.Line.Version == version,
                "NL-L13 status level: a status ('Oxygen critically low!') posted again every frame must fade in once (version " + version + ", got " + status.Line.Version + ") and follow a warning tip's alpha at every 0.05 s step to 1 at 0.15 s, at the warning level 1, with no stock lane alpha (about 0.2, inferred from the ink colour (113, 85, 11) against (250, 191, 33) in r1-81-underwater-godoff-08 and X8) in the line's input; got "
                + (same ? "the same alpha" : worst) + ". This pins the line only: that the renderer writes the line's alpha unscaled is not run offline.");
        }

        // NL-L9: an entry that left the queue cuts the line at once, and a blank one never shows.
        private static void Vanished(Action<bool, string> assert)
        {
            var rig = new Rig();
            rig.Queue.Post(NotificationLane.Tip, NotificationTier.Warning, "Warn", "x");
            rig.Sync();
            rig.RunTo(1f);
            int version = rig.Line.Version;
            rig.Queue.Clear();
            rig.Sync();
            assert(!rig.Line.Active && rig.Alpha() == 0f && rig.Line.Version != version && rig.Line.Idle,
                "NL-L9 vanished: a message the queue dropped (a session reset) must stop showing in the same frame, alpha 0 and the line idle.");

            var blank = new Rig();
            blank.Queue.Post(NotificationLane.Tip, NotificationTier.Warning, " ", "\n  ");
            blank.Sync();
            blank.RunTo(1f);
            assert(!blank.Line.Active && blank.Alpha() == 0f,
                "NL-L9 blank: an entry with no text must not show.");
        }

        // LR-D1: the replay's entry hook reaches a view that wants it and changes nothing for one that does not, and the warning line it feeds shows what the replay delivers.
        private static void EntryHook(Action<bool, string> assert)
        {
            var plain = new LogView();
            var entries = new EntryView();
            var plainClock = new Clock();
            var entryClock = new Clock();
            NotificationQueue plainQueue = new NotificationQueue(NotificationDurations.Vanilla, () => plainClock.Now);
            NotificationQueue entryQueue = new NotificationQueue(NotificationDurations.Vanilla, () => entryClock.Now);
            var plainReplay = new NotificationPrefabReplay(0.25f);
            var entryReplay = new NotificationPrefabReplay(0.25f);

            int replays = 0;
            string lineText = null;
            for (int step = 0; step < 40; step++)
            {
                float now = step * 0.25f;
                plainClock.Now = now;
                entryClock.Now = now;
                if (step == 1)
                {
                    foreach (NotificationQueue queue in new[] { plainQueue, entryQueue })
                    {
                        queue.Post(NotificationLane.Tip, NotificationTier.Info, "Tip", "Body");
                        queue.Post(NotificationLane.Tip, NotificationTier.Warning, "Warn", "Body");
                        queue.PostStatus("Drowning\nGet air");
                    }
                }

                plainQueue.Tick();
                entryQueue.Tick();
                plainReplay.Replay(plain, plainQueue, 1f);
                entryReplay.Replay(entries, entryQueue, 1f);
                entries.Line.Step(now);
                if (step == 3)
                    lineText = entries.Line.Text;
                replays++;
            }

            bool same = plain.Log.Count > 0 && plain.Log.Count == entries.Log.Count;
            for (int i = 0; same && i < plain.Log.Count; i++)
                same = plain.Log[i] == entries.Log[i];
            assert(same,
                "LR-D1 unchanged: a view without the entry hook must get exactly the calls it got before, and a view with it the same calls; got " + plain.Log.Count + " and " + entries.Log.Count + " calls.");

            int perLane = NotificationQueue.VisiblePerLane;
            bool everySlot = entries.Slots.Count == replays * 3 * perLane;
            int withEntry = 0;
            long tipSequence = -1;
            for (int i = 0; i < entries.Slots.Count; i++)
            {
                if (entries.Slots[i].Sequence >= 0)
                    withEntry++;
                if (entries.Slots[i].Lane == HudNotificationLane.Tip && entries.Slots[i].Index == 0 && entries.Slots[i].Sequence >= 0 && tipSequence < 0)
                    tipSequence = entries.Slots[i].Sequence;
            }

            assert(everySlot && withEntry > 0 && withEntry < entries.Slots.Count && tipSequence >= 0 && entries.FirstTipHeader == "Warn",
                "LR-D1 hook: a view with the hook must get every slot of every lane on every replay (" + replays * 3 * perLane + "), an entry for the queued ones and null for the rest; got "
                + entries.Slots.Count + " slots, " + withEntry + " with an entry.");
            assert(lineText == "DROWNING  GET AIR",
                "LR-D1 line: the warning line fed by the replay's slots must show the danger status first, 0.5 s after the posts; got " + (lineText ?? "nothing") + ".");
        }

        // LR-H1: the hide set holds only what it switched off, lists them while engaged and gives them back.
        private static void ForcedOff(Action<bool, string> assert)
        {
            var set = new VisorForcedOff<Part>(part => !part.Destroyed, part => part.Off, (part, off) => part.Off = off);
            var a = new Part();
            var already = new Part { Off = true };
            var c = new Part();
            var dead = new Part { Destroyed = true };
            var parts = new List<Part> { a, already, c, dead };
            set.Hide(parts);
            bool engaged = a.Off && c.Off && already.Off && !dead.Off && set.Count == 2;
            set.Hide(parts);
            bool again = set.Count == 2;
            set.Restore();
            assert(engaged && again && !a.Off && !c.Off && already.Off && set.Count == 0,
                "LR-H1 hide set: engaging must hide the live parts that were showing and list those two, a second pass must not list them again, and restoring must show them and leave the already hidden one off; got "
                + "engaged " + engaged + ", again " + again + ", after " + a.Off + "/" + c.Off + "/" + already.Off + " with " + set.Count + " held.");
            set.Restore();
            assert(set.Count == 0 && !a.Off, "LR-H1 detached: restoring an empty set must change nothing.");

            var late = new Part();
            var gone = new Part();
            set.Hide(new List<Part> { late, gone });
            gone.Destroyed = true;
            set.Hide(new List<Part>());
            assert(set.Count == 1 && set.Held[0] == late,
                "LR-H1 pruned: a held part that was destroyed must leave the set on the next pass, so it does not grow for the session; got " + set.Count + " held.");
        }

        private static bool Near(float a, float b, float tolerance) => Math.Abs(a - b) <= tolerance;

        private static string F(float value) => value.ToString("0.###", CultureInfo.InvariantCulture);

        // A fixed-advance face: every character is ten frame px wide, so the 720 px limit is 72 characters.
        private static float Width(string text) => text.Length * 10f;

        private static string Text(string header, string body) => VisorNoticeRules.TextOf(header, body, Width);

        private sealed class Part
        {
            internal bool Off;
            internal bool Destroyed;
        }

        private sealed class Clock
        {
            internal float Now;
        }

        // A real queue on a hand-set clock feeding the warning line the way the replay does: every visible slot of every lane each frame, then a step.
        private sealed class Rig
        {
            private int _ticks;

            internal readonly Clock Clock = new Clock();
            internal readonly NotificationQueue Queue;
            internal readonly VisorNoticeLine Line = new VisorNoticeLine(Width);

            // Two raw status texts re-posted every half second, as status effects do while they last.
            internal string Keep;
            internal string Keep2;

            internal Rig()
            {
                Queue = new NotificationQueue(NotificationDurations.Vanilla, () => Clock.Now);
            }

            private float Time => _ticks * Step;

            internal float Alpha() => Line.Alpha(Time);

            // Feeds the slots and steps the line at the current time.
            internal void Sync()
            {
                Clock.Now = Time;
                Queue.Tick();
                for (int lane = 0; lane < NotificationQueue.LaneCount; lane++)
                {
                    int count = Queue.VisibleCount((NotificationLane)lane);
                    for (int index = 0; index < NotificationQueue.VisiblePerLane; index++)
                        Line.Set((NotificationLane)lane, index, index < count ? Queue.GetVisible((NotificationLane)lane, index) : null);
                }

                Line.Step(Time);
            }

            // Runs frames of 0.05 s up to time.
            internal void RunTo(float time)
            {
                int target = (int)Math.Round(time / Step);
                while (_ticks < target)
                {
                    _ticks++;
                    Clock.Now = Time;
                    if (Keep != null && _ticks % 10 == 0)
                        Queue.PostStatus(Keep);
                    if (Keep2 != null && _ticks % 10 == 0)
                        Queue.PostStatus(Keep2);
                    Sync();
                }
            }
        }

        // The notification view as the replay sees it, logging each call.
        private class LogView : IHudNotificationView
        {
            internal readonly List<string> Log = new List<string>();

            public void SetCard(HudNotificationLane lane, int index, string header, string body, bool warning, bool active) =>
                Log.Add("card " + lane + index + " " + header + "|" + body + "|" + warning + "|" + active);

            public float PlayShow(HudNotificationLane lane, int index)
            {
                Log.Add("show " + lane + index);
                return 0.2f;
            }

            public float PlayHide(HudNotificationLane lane, int index)
            {
                Log.Add("hide " + lane + index);
                return 0.25f;
            }

            public float PlayWarning(HudNotificationLane lane, int index)
            {
                Log.Add("warn " + lane + index);
                return 0.4f;
            }

            public void SetLaneAlpha(HudNotificationLane lane, float alpha) => Log.Add("alpha " + lane + " " + alpha.ToString("0.###", CultureInfo.InvariantCulture));
        }

        private sealed class EntryView : LogView, IVisorNotificationEntries
        {
            internal readonly List<Slot> Slots = new List<Slot>();
            internal readonly VisorNoticeLine Line = new VisorNoticeLine(Width);
            internal string FirstTipHeader;

            public void SetEntry(HudNotificationLane lane, int index, NotificationEntry entry)
            {
                Slots.Add(new Slot { Lane = lane, Index = index, Sequence = entry != null ? entry.Sequence : -1 });
                if (FirstTipHeader == null && lane == HudNotificationLane.Tip && index == 0 && entry != null)
                    FirstTipHeader = entry.Header;
                Line.Set((NotificationLane)lane, index, entry);
            }
        }

        private struct Slot
        {
            internal HudNotificationLane Lane;
            internal int Index;
            internal long Sequence;
        }
    }
}
