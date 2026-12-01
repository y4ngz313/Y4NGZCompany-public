using System;
using System.Collections.Generic;
using Y4NGZUI.Themes.Immersive;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// The frame moon card's engine-free rules: how the header, summary, weather, hazard grade and security text become the twelve printed
    /// pieces and where they sit, the character budget's print over time, the caret, the globe's turn, the leader's run, the
    /// fades, the rows' flow, and the cuts and the second conditions row (<see cref="VisorMoonCardModel"/>). The expected numbers are
    /// the approved picture's and clip's own (30 fps) and the rules of the row layout.
    /// </summary>
    internal static class VisorMoonCardRows
    {
        private const float Advance = 0.8596f; // the frame font's advance per px of cap, as measured
        private const string Summary = "POPULATION: Abandoned\nCONDITIONS: Arid, thick haze\nFAUNA: Unknown";
        private const string WrapSummary = "CONDITIONS: Humid. Rough terrain. Teeming with plant-life.";
        private const string Active = "FACILITY SECURITY: ACTIVE";
        private const string Inactive = "FACILITY SECURITY: INACTIVE";

        internal static void Run(Action<bool, string> assert)
        {
            HeaderSplitsIntoNumberAndName(assert);
            NamesAreCutAtTheirRoom(assert);
            ConditionsAreParsedFromTheSummary(assert);
            NoConditionsLinePrintsNothingForIt(assert);
            ConditionsBreakOverTwoRows(assert);
            WeatherWordsAreCutAtTheirRoom(assert);
            OnlyAStormPrintsInWarningWithTheBolt(assert);
            BoltComesWithTheFirstLetterOfTheWeather(assert);
            SecurityHasThreeStates(assert);
            CardEndsWithTheSecurityLine(assert);
            HazardGradeIsALabelAndAValue(assert);
            RowsFlowAtThePicturesPitch(assert);
            SecondRowMovesTheRowsBelow(assert);
            HazardLineHasItsOwnLook(assert);
            HazardPrintsAfterTheConditions(assert);
            RowsConvergeWithoutTouching(assert);
            ConditionsStayClearOfTheBolt(assert);
            PrintSpendsOneBudgetInPieceOrder(assert);
            PrintEndsAtItsWindow(assert);
            LongerTextPrintsOverTheSameWindow(assert);
            TurnEasesOutFromMinusSixteen(assert);
            LeaderRunsFromTheMarkToItsEnd(assert);
            RimAndWiresFadeIn(assert);
            CardFadesOutOnHide(assert);
            CaretFollowsThePrintHead(assert);
            CaretHeightFollowsThePiece(assert);
            CaretStaysAfterACompletePiece(assert);
            CaretGoesWhenThePrintEnds(assert);
            CaretCrossesToTheSecondRow(assert);
            CaretClearsAnEllipsis(assert);
            LinesFallAlongTheirSlopes(assert);
            PiecesStartAtTheirPlaces(assert);
            SecurityValueFollowsItsLabel(assert);
            ThreeDigitNumbersMoveTheColumn(assert);
            SizesAndLevelsAreThePictures(assert);
            CoverHoldsTheGlobeAndTheText(assert);
            CardClearsTheChat(assert);
        }

        private static void HeaderSplitsIntoNumberAndName(Action<bool, string> assert)
        {
            var fresh = new VisorMoonCardModel();
            string got = string.Empty;
            bool all = Prints(fresh, "LANDING", string.Empty, string.Empty, ref got);
            all &= Header("41 Experimentation", "41", "EXPERIMENTATION", ref got);
            all &= Header("5 Embrion", "5", "EMBRION", ref got);
            all &= Header("Gordion", string.Empty, "GORDION", ref got);
            all &= Header("Spoo-Gab", string.Empty, "SPOO-GAB", ref got);
            all &= Header("7 Dine ", "7", "DINE", ref got);
            all &= Header(null, string.Empty, string.Empty, ref got);
            all &= Header(string.Empty, string.Empty, string.Empty, ref got);
            assert(all,
                $"MC-H1: a fresh card prints LANDING alone; the header splits into its leading number and the name in capitals ('41 Experimentation', '5 Embrion', '7 Dine ' trimmed); Gordion and a challenge week's Spoo-Gab have no number; no header has neither (got{got}).");
        }

        // The name's room is the px from its x to the text's right limit (x 1240) over the measured advance: 21 glyphs from x 618.1 (a one- or two-digit number), 26 from x 484 (no number),
        // 19 after a three-digit number, whose column shift stays. A longer name keeps its start and the ellipsis inside the limit.
        private static void NamesAreCutAtTheirRoom(Action<bool, string> assert)
        {
            string got = string.Empty;
            string whole19 = "RESEARCHER_6_X1753B";
            bool cuts = NameCut("Researcher_6_x1753B", whole19, ref got);
            cuts &= NameCut("41 Researcher_6_x1753B", whole19, ref got);
            cuts &= NameCut("41 " + new string('a', 21), new string('A', 21), ref got);
            cuts &= NameCut("41 " + new string('a', 22), new string('A', 20) + "\u2026", ref got);
            cuts &= NameCut("5 " + new string('a', 22), new string('A', 20) + "\u2026", ref got);
            cuts &= NameCut(new string('a', 26), new string('A', 26), ref got);
            cuts &= NameCut(new string('a', 27), new string('A', 25) + "\u2026", ref got);
            cuts &= NameCut("220 " + new string('a', 19), new string('A', 19), ref got);
            cuts &= NameCut("220 " + new string('a', 20), new string('A', 18) + "\u2026", ref got);
            cuts &= NameCut("41 " + new string('a', 19) + " bcdef", new string('A', 19) + "\u2026", ref got); // the space left before the ellipsis is dropped

            VisorMoonCardModel two = WithHeader("41 Experimentation");
            VisorMoonCardModel bare = WithHeader("Gordion");
            VisorMoonCardModel three = WithHeader("220 Assurance");
            bool limits = two.GlyphLimit(VisorMoonCardPiece.Name) == 21 && bare.GlyphLimit(VisorMoonCardPiece.Name) == 26 && three.GlyphLimit(VisorMoonCardPiece.Name) == 19
                && two.CutLimit(VisorMoonCardPiece.Name) == 21 && bare.CutLimit(VisorMoonCardPiece.Name) == 26 && three.CutLimit(VisorMoonCardPiece.Name) == 19;

            VisorMoonCardModel dots = WithHeader("41 " + new string('a', 22));
            bool changed = dots.SetEllipsis("...");
            string dotted = dots.Text(VisorMoonCardPiece.Name);
            bool same = dots.SetEllipsis("...");
            dots.SetHeader("12 " + new string('a', 22));
            string kept = dots.Text(VisorMoonCardPiece.Name);
            string expectedDots = new string('A', 18) + "...";
            assert(cuts && limits && changed && dotted == expectedDots && !same && kept == expectedDots && dots.Text(VisorMoonCardPiece.Number) == "12",
                $"MC-N1: the name's glyph limit is floor((1240 - x + 6.51) / (0.8596 * 26 + 6.51)): 21 after a one- or two-digit number, 26 with none, 19 after three digits (got {two.GlyphLimit(VisorMoonCardPiece.Name)}, {bare.GlyphLimit(VisorMoonCardPiece.Name)}, {three.GlyphLimit(VisorMoonCardPiece.Name)}); RESEARCHER_6_X1753B (19) prints whole with and without a number; the limit prints whole and one more is cut to the limit less one and the ellipsis; no name's last glyph ends past x 1240; a space left before the ellipsis is dropped; a font without the ellipsis cuts to 18 letters and '...', also for a header that comes later (got{got}; '{dotted}', '{kept}').");
        }

        private static void ConditionsAreParsedFromTheSummary(Action<bool, string> assert)
        {
            string got = string.Empty;
            bool all = Conditions(Summary, "ARID, THICK HAZE", ref got);
            all &= Conditions("WEATHER: Stormy\n" + Summary, "ARID, THICK HAZE", ref got);
            all &= Conditions("WEATHER: Stormy\r\nPOPULATION: Abandoned\r\nCONDITIONS: Arid, thick haze\r\nFAUNA: Unknown", "ARID, THICK HAZE", ref got);
            all &= Conditions("POPULATION: Abandoned\n   conditions:   Arid, thick haze  \nCONDITIONS: Other", "ARID, THICK HAZE", ref got);
            assert(all,
                $"MC-C1: the conditions are the text after CONDITIONS: on the first line that starts with it, in capitals and trimmed: with a WeatherRegistry WEATHER: line first, with CRLF, with leading spaces and lower case, and the first of two lines (got{got}).");
        }

        private static void NoConditionsLinePrintsNothingForIt(Action<bool, string> assert)
        {
            var none = Sample(Active, "Stormy");
            none.SetSummary("POPULATION: Abandoned\nFAUNA: Unknown");
            bool absent = none.Text(VisorMoonCardPiece.ConditionsLabel).Length == 0 && none.Text(VisorMoonCardPiece.ConditionsValue).Length == 0
                && none.Text(VisorMoonCardPiece.ConditionsValue2).Length == 0;
            bool others = none.Text(VisorMoonCardPiece.Name) == "EXPERIMENTATION" && none.Text(VisorMoonCardPiece.WeatherValue) == "STORMY"
                && none.Text(VisorMoonCardPiece.SecurityLabel) == "FACILITY SECURITY:";
            float securityY = none.BaselineY(VisorMoonCardPiece.SecurityLabel, 484f);
            bool places = Near(none.X(VisorMoonCardPiece.SecurityLabel, Advance), 488f, 0.01f) && Near(none.BaselineY(VisorMoonCardPiece.WeatherLabel, 484f), 673.1f, 0.01f)
                && Near(securityY, 728.5f, 0.01f) && Near(none.Slope(VisorMoonCardPiece.SecurityLabel), -0.0028f, 5e-5f);
            int printed = none.Printed(3.6f);
            int all = none.Printed(4.4f);
            bool empty = none.SetSummary(null) == false && none.SetSummary("WEATHER: Clear") == false;
            assert(absent && others && places && printed == 37 && all == 61 && empty,
                $"MC-C2: with no conditions line neither the label nor a row prints, the other pieces keep their text, and the rows below move up: the security line sits 55.4 below the weather row (y 728.5 at x 484, got {securityY:0.0}); the main print is 37 characters, all 61 at 4.4 s (got {printed}, {all}).");
        }

        // The conditions' first row holds what fits the limit (27 glyphs from x 668); a longer text breaks at the last space that leaves the first row within it (the space is dropped), a first word longer than the row
        // splits at the row's end, and the rest is the second row, cut with the ellipsis inside the limit: never a third row.
        private static void ConditionsBreakOverTwoRows(Action<bool, string> assert)
        {
            string got = string.Empty;
            string ellipsis = "\u2026";
            const string stock = "Previously mined for its rich industrial resources, liquidation is now largely an ocean moon.";
            bool all = Rows("Arid, thick haze", "ARID, THICK HAZE", string.Empty, ref got);
            all &= Rows(new string('a', 27), new string('A', 27), string.Empty, ref got);
            all &= Rows("Humid. Rough terrain. Teeming with plant-life.", "HUMID. ROUGH TERRAIN.", "TEEMING WITH PLANT-LIFE.", ref got);
            all &= Rows("Arid. Thick haze, worsened by industrial artifacts.", "ARID. THICK HAZE, WORSENED", "BY INDUSTRIAL ARTIFACTS.", ref got);
            all &= Rows("No land masses. Continual storms.", "NO LAND MASSES. CONTINUAL", "STORMS.", ref got);
            all &= Rows(new string('a', 27) + " bcd", new string('A', 27), "BCD", ref got); // the dropped space leaves the first row exactly at the limit
            all &= Rows(new string('a', 30), new string('A', 27), "AAA", ref got); // a first word longer than the row is split at the row's end
            all &= Rows(new string('a', 60), new string('A', 27), new string('A', 25) + ellipsis, ref got);
            all &= Rows(stock, "PREVIOUSLY MINED FOR ITS", "RICH INDUSTRIAL RESOURCES" + ellipsis, ref got);
            all &= Rows(new string('a', 27) + " " + new string('b', 27), new string('A', 27), new string('B', 27), ref got); // the second row is whole up to 27
            all &= Rows(new string('a', 27) + " " + new string('b', 28), new string('A', 27), new string('B', 25) + ellipsis, ref got); // and cut to 26 beyond it

            var dots = new VisorMoonCardModel();
            dots.SetAdvance(Advance);
            dots.SetSummary("CONDITIONS: " + stock);
            bool changed = dots.SetEllipsis("...");
            string first = dots.Text(VisorMoonCardPiece.ConditionsValue);
            string second = dots.Text(VisorMoonCardPiece.ConditionsValue2);
            bool same = dots.SetEllipsis("...");
            bool dotted = changed && !same && first == "PREVIOUSLY MINED FOR ITS" && second == "RICH INDUSTRIAL RESOURCE...";
            var fits = new VisorMoonCardModel();
            fits.SetAdvance(Advance);
            fits.SetSummary("CONDITIONS: " + new string('a', 27));
            bool back = fits.SetSummary("CONDITIONS: " + new string('a', 28)) && fits.Text(VisorMoonCardPiece.ConditionsValue2).Length > 0
                && fits.SetSummary("CONDITIONS: " + new string('a', 27)) && fits.Text(VisorMoonCardPiece.ConditionsValue2).Length == 0;
            assert(all && dotted && back,
                $"MC-K1: a conditions text of 27 characters prints on one row; a longer one breaks at the last space that leaves the first row within 27 (the space dropped: 'HUMID. ROUGH TERRAIN.' / 'TEEMING WITH PLANT-LIFE.'), a first word over 27 splits at 27, the rest is the second row, cut to 26 and the ellipsis when over 27, never a third row; with '...' the second row keeps 24 and the dots; the second row goes when the text shortens (got{got}; '{first}' / '{second}').");
        }

        private static void WeatherWordsAreCutAtTheirRoom(Action<bool, string> assert)
        {
            var model = Sample(Active, new string('a', 28));
            string cut = model.Text(VisorMoonCardPiece.WeatherValue);
            bool inkCut = cut == new string('A', 25) + "\u2026" && !model.Warning(VisorMoonCardPiece.WeatherValue) && !model.BoltShown(model.Printed(10f))
                && model.Text(VisorMoonCardPiece.WeatherLabel) == "WEATHER" && model.Printed(10f) == 7 + 2 + 15 + 7 + 26 + 10 + 16 + 18 + 6
                && ValueEnd(cut.Length) + Overhang(cut, 22f) <= VisorMoonCardModel.TextRight;
            bool dots = model.SetEllipsis("...") && model.Text(VisorMoonCardPiece.WeatherValue) == new string('A', 24) + "...";
            model.SetWeather(new string('a', 27));
            bool whole = model.Text(VisorMoonCardPiece.WeatherValue) == new string('A', 27);
            int clearLimit = model.GlyphLimit(VisorMoonCardPiece.WeatherValue);
            model.SetEllipsis("\u2026");
            int clearCut = model.CutLimit(VisorMoonCardPiece.WeatherValue);
            model.SetWeather("Stormy");
            int stormLimit = model.GlyphLimit(VisorMoonCardPiece.WeatherValue);
            int stormCut = model.CutLimit(VisorMoonCardPiece.WeatherValue);
            bool storm = model.Text(VisorMoonCardPiece.WeatherValue) == "STORMY" && model.Warning(VisorMoonCardPiece.WeatherValue)
                && model.BoltShown(model.Printed(10f)) && Near(model.X(VisorMoonCardPiece.WeatherValue, Advance), 687.5f, 0.01f);
            assert(inkCut && dots && whole && storm && clearLimit == 27 && stormLimit == 26 && clearCut == 26 && stormCut == 25,
                $"MC-K2: a weather word prints on one row: 27 glyphs whole from x 668 and 26 from a storm's x 687.5 (got {clearLimit}, {stormLimit}); a cut word keeps one glyph less for the ellipsis's overhang, 26 and 25 (got {clearCut}, {stormCut}); 27 print whole and 28 print 25 and the ellipsis, in ink with no bolt, the ink ending by x 1240 ('{cut}'; with '...' it keeps 24 and the dots); the print budget counts the cut text; STORMY still prints whole in the warning colour with the bolt.");
        }

        private static void OnlyAStormPrintsInWarningWithTheBolt(Action<bool, string> assert)
        {
            string[] words = { "Clear", "Dust Clouds", "Rainy", "Foggy", "Flooded", "Eclipsed", "Tornado" };
            bool inks = true;
            string got = string.Empty;
            foreach (string word in words)
            {
                var model = Sample(Active, word);
                bool ink = !model.Warning(VisorMoonCardPiece.WeatherValue) && !model.BoltShown(model.Printed(10f))
                    && Near(model.Level(VisorMoonCardPiece.WeatherValue), 1f, 1e-4f) && Near(model.X(VisorMoonCardPiece.WeatherValue, Advance), 668f, 0.01f)
                    && model.Text(VisorMoonCardPiece.WeatherValue) == word.ToUpperInvariant() && model.Text(VisorMoonCardPiece.WeatherLabel) == "WEATHER";
                inks &= ink;
                got += $" {word}:{ink}";
            }

            var storm = Sample(Active, "Stormy");
            bool warns = storm.Warning(VisorMoonCardPiece.WeatherValue) && storm.BoltShown(storm.Printed(10f))
                && Near(storm.Level(VisorMoonCardPiece.WeatherValue), 1f, 1e-4f) && Near(storm.X(VisorMoonCardPiece.WeatherValue, Advance), 687.5f, 0.01f)
                && !storm.Warning(VisorMoonCardPiece.WeatherLabel) && !storm.Warning(VisorMoonCardPiece.ConditionsValue);
            bool changes = !storm.SetWeather("Stormy") && storm.SetWeather("Clear") && !storm.Warning(VisorMoonCardPiece.WeatherValue);
            var empty = Sample(Active, null);
            bool none = empty.Text(VisorMoonCardPiece.WeatherLabel).Length == 0 && empty.Text(VisorMoonCardPiece.WeatherValue).Length == 0
                && !empty.BoltShown(empty.Printed(10f)) && empty.Printed(10f) == 87 - 13;
            assert(inks && warns && changes && none,
                $"MC-W1: STORMY alone prints in the warning colour with the bolt and starts at x 687.5; every stock weather and a modded one print in ink at level 1 with no bolt from x 668 (got{got}); an empty word prints no weather line.");
        }

        private static void BoltComesWithTheFirstLetterOfTheWeather(Action<bool, string> assert)
        {
            var storm = Sample(Active, "Stormy");
            int beforeValue = 7 + 2 + 15 + 7; // LANDING, 41, EXPERIMENTATION, WEATHER
            bool timed = !storm.BoltShown(0) && !storm.BoltShown(beforeValue) && storm.BoltShown(beforeValue + 1) && storm.BoltShown(87);
            var calm = Sample(Active, "Clear");
            bool never = !calm.BoltShown(beforeValue + 1) && !calm.BoltShown(87);
            assert(timed && never, "MC-W2: in a storm the bolt appears with the S of STORMY (the 32nd character) and stays; in any other weather it never does.");
        }

        private static void SecurityHasThreeStates(Action<bool, string> assert)
        {
            var on = Sample(Active, "Clear");
            var off = Sample(Inactive, "Clear");
            var none = Sample(string.Empty, "Clear");
            var unknown = Sample("FACILITY SECURITY: UNKNOWN", "Clear");
            var lower = Sample("facility security: active", "Clear");
            var nothing = Sample(null, "Clear");
            bool onOk = on.Text(VisorMoonCardPiece.SecurityLabel) == "FACILITY SECURITY:" && on.Text(VisorMoonCardPiece.SecurityValue) == "ACTIVE"
                && on.Warning(VisorMoonCardPiece.SecurityValue) && Near(on.Level(VisorMoonCardPiece.SecurityValue), 1f, 1e-4f)
                && Near(on.PrintEnd, 4.4f, 1e-4f) && Near(on.Level(VisorMoonCardPiece.SecurityLabel), 0.6f, 1e-4f) && !on.Warning(VisorMoonCardPiece.SecurityLabel);
            bool offOk = off.Text(VisorMoonCardPiece.SecurityLabel) == "FACILITY SECURITY:" && off.Text(VisorMoonCardPiece.SecurityValue) == "INACTIVE"
                && !off.Warning(VisorMoonCardPiece.SecurityValue) && Near(off.Level(VisorMoonCardPiece.SecurityValue), 0.6f, 1e-4f) && Near(off.PrintEnd, 4.4f, 1e-4f);
            bool noneOk = true;
            foreach (VisorMoonCardModel model in new[] { none, unknown, nothing })
            {
                noneOk &= model.Text(VisorMoonCardPiece.SecurityLabel).Length == 0 && model.Text(VisorMoonCardPiece.SecurityValue).Length == 0
                    && !model.Warning(VisorMoonCardPiece.SecurityValue) && Near(model.PrintEnd, 3.6f, 1e-4f);
            }

            bool lowerOk = lower.Text(VisorMoonCardPiece.SecurityLabel) == "FACILITY SECURITY:" && lower.Text(VisorMoonCardPiece.SecurityValue) == "ACTIVE";
            var changing = Sample(Active, "Clear");
            bool changes = !changing.SetSecurity(Active) && changing.SetSecurity(Inactive) && !changing.Warning(VisorMoonCardPiece.SecurityValue)
                && changing.SetSecurity(string.Empty) && Near(changing.PrintEnd, 3.6f, 1e-4f) && changing.SetSecurity(Active) && changing.Warning(VisorMoonCardPiece.SecurityValue);
            assert(onOk && offOk && noneOk && lowerOk && changes,
                $"MC-S1: ACTIVE prints in the warning colour at level 1 and INACTIVE in ink at 0.6 under the label FACILITY SECURITY: (level 0.6), both ending the print at 4.4 s; an empty, null or unknown status prints no line and ends it at 3.6 s; the line can arrive and change while the card shows (got {onOk}, {offOk}, {noneOk}, {lowerOk}, {changes}).");
        }

        // The card prints twelve pieces, the security value last: the conditions' second row follows the first, and the hazard line sits between the conditions and the security line.
        // The sample with the grade B is 94 characters, 70 before the security line and 24 in it; the clip's card without a grade is 87 (MC-T1). The most the limits allow before the security line is
        // LANDING 7, a name of 26 glyphs (no number: with a two-digit number it is 2 + 21, with three digits 3 + 19), WEATHER 7 and a weather word of 27, CONDITIONS 10 and two rows of 27,
        // HAZARD 6 and a grade of 27: 164, and 188 with the ACTIVE line of 24.
        private static void CardEndsWithTheSecurityLine(Action<bool, string> assert)
        {
            var model = Sample(Active, "Stormy", "B");
            int total = 0;
            for (int i = 0; i < VisorMoonCardModel.PieceCount; i++)
                total += model.Text((VisorMoonCardPiece)i).Length;
            bool ends = VisorMoonCardModel.PieceCount == 12 && (int)VisorMoonCardPiece.SecurityValue == VisorMoonCardModel.PieceCount - 1
                && (int)VisorMoonCardPiece.ConditionsValue2 == (int)VisorMoonCardPiece.ConditionsValue + 1
                && (int)VisorMoonCardPiece.HazardLabel == (int)VisorMoonCardPiece.ConditionsValue2 + 1 && (int)VisorMoonCardPiece.SecurityLabel == (int)VisorMoonCardPiece.HazardValue + 1;
            bool sample = ends && total == 94 && model.Printed(10f) == 94 && model.Shown(VisorMoonCardPiece.SecurityValue, 94) == 6 && model.Printed(3.6f) == 70;

            VisorMoonCardModel most = Fullest();
            int mostTotal = 0;
            for (int i = 0; i < VisorMoonCardModel.PieceCount; i++)
                mostTotal += most.Text((VisorMoonCardPiece)i).Length;
            bool limits = most.GlyphLimit(VisorMoonCardPiece.Name) == 26 && most.GlyphLimit(VisorMoonCardPiece.WeatherValue) == 27
                && most.GlyphLimit(VisorMoonCardPiece.ConditionsValue) == 27 && most.GlyphLimit(VisorMoonCardPiece.HazardValue) == 27;
            bool fullest = limits && mostTotal == 188 && most.Printed(3.6f) == 164 && most.Printed(10f) == 188;
            assert(sample && fullest,
                $"MC-R1: the card prints twelve pieces, the conditions' second row after the first, the hazard line after them and the security value last: the sample with grade B is 94 characters, 70 before the security line and 24 in it (got {total}); the most the limits allow is 164 before the security line (7 + 26 + 7 + 27 + 10 + 27 + 27 + 6 + 27) and 188 in all (got {mostTotal}), nothing after.");
        }

        private static void HazardGradeIsALabelAndAValue(Action<bool, string> assert)
        {
            var model = new VisorMoonCardModel();
            bool first = model.SetRisk("B") && model.Text(VisorMoonCardPiece.HazardLabel) == "HAZARD" && model.Text(VisorMoonCardPiece.HazardValue) == "B";
            bool same = !model.SetRisk(" b ");
            bool plus = model.SetRisk("S+") && model.Text(VisorMoonCardPiece.HazardValue) == "S+";
            bool word = model.SetRisk("Safe") && model.Text(VisorMoonCardPiece.HazardValue) == "SAFE" && model.Text(VisorMoonCardPiece.HazardLabel) == "HAZARD";
            bool cleared = model.SetRisk("  ") && model.Text(VisorMoonCardPiece.HazardLabel).Length == 0 && model.Text(VisorMoonCardPiece.HazardValue).Length == 0 && !model.SetRisk(null) && !model.SetRisk(string.Empty);
            var fresh = new VisorMoonCardModel();
            bool none = fresh.Text(VisorMoonCardPiece.HazardLabel).Length == 0 && fresh.Text(VisorMoonCardPiece.HazardValue).Length == 0;

            var cut = new VisorMoonCardModel();
            cut.SetAdvance(Advance);
            cut.SetRisk(new string('a', 27));
            string whole = cut.Text(VisorMoonCardPiece.HazardValue);
            cut.SetRisk(new string('a', 28));
            string longer = cut.Text(VisorMoonCardPiece.HazardValue);
            cut.SetRisk(new string('a', 24) + " bcdef");
            string spaced = cut.Text(VisorMoonCardPiece.HazardValue);
            bool dots = cut.SetEllipsis("...") && cut.Text(VisorMoonCardPiece.HazardValue) == new string('A', 24) + "...";
            float inkEnd = ValueEnd(longer.Length) + Overhang(longer, 22f);
            assert(first && same && plus && word && cleared && none && whole == new string('A', 27) && longer == new string('A', 25) + "\u2026" && spaced == new string('A', 24) + "\u2026" && dots
                && inkEnd <= VisorMoonCardModel.TextRight && cut.GlyphLimit(VisorMoonCardPiece.HazardValue) == 27 && cut.CutLimit(VisorMoonCardPiece.HazardValue) == 27,
                $"MC-G1: a hazard grade prints as the label HAZARD and the grade in capitals, trimmed (B, S+, Safe); an empty, blank or null grade prints neither, and neither does a card that never had one; a grade of 27 characters (the limit from x 668) prints whole, a longer one its first 25 and the ellipsis (the ellipsis's overhang costs a glyph; its ink ends at x {inkEnd:0.0}) with no space before it, with '...' it keeps 24 and the dots, three ordinary cells (got '{whole}', '{longer}', '{spaced}').");
        }

        // The info rows flow at the picture's pitch: the first printed one at y 673.1 (at x 484), each next printed row 50.5 below it, the conditions' second row 30 below its first and the row after it 50.5 below that, and
        // the security line 55.4 below the last printed info row; a row that is not printed takes no place. Slope is a function of the row's Y484 (the points 0.0272 at 564.1, 0.0199 at 605, 0.0081 at 673.1, -0.0014 at 723.6 and -0.0173
        // at 779, the last segment's rate below), the second conditions row parallel to its first. A label and its value share one line.
        private static void RowsFlowAtThePicturesPitch(Action<bool, string> assert)
        {
            VisorMoonCardPiece weather = VisorMoonCardPiece.WeatherLabel;
            VisorMoonCardPiece conditions = VisorMoonCardPiece.ConditionsLabel;
            VisorMoonCardPiece second = VisorMoonCardPiece.ConditionsValue2;
            VisorMoonCardPiece hazard = VisorMoonCardPiece.HazardLabel;
            VisorMoonCardPiece security = VisorMoonCardPiece.SecurityLabel;
            string got = string.Empty;
            bool ok = Layout(Sample(Active, "Stormy"), "picture", new[] { weather, conditions, security }, new[] { 673.1f, 723.6f, 779f }, new[] { 0.0081f, -0.0014f, -0.0173f }, ref got);
            ok &= Layout(Sample(Active, "Stormy", "C"), "usual", new[] { weather, conditions, hazard, security }, new[] { 673.1f, 723.6f, 774.1f, 829.5f },
                new[] { 0.0081f, -0.0014f, -0.0159f, -0.0318f }, ref got);
            ok &= Layout(Wrapped(Active, "Stormy", "C"), "wrapped", new[] { weather, conditions, second, hazard, security }, new[] { 673.1f, 723.6f, 753.6f, 804.1f, 859.5f },
                new[] { 0.0081f, -0.0014f, -0.0014f, -0.0245f, -0.0404f }, ref got);
            VisorMoonCardModel noConditions = Sample(Active, "Stormy", "B");
            noConditions.SetSummary("FAUNA: Unknown");
            ok &= Layout(noConditions, "noConditions", new[] { weather, hazard, security }, new[] { 673.1f, 723.6f, 779f }, new[] { 0.0081f, -0.0014f, -0.0173f }, ref got);
            ok &= Layout(Sample(Active, null), "noWeather", new[] { conditions, security }, new[] { 673.1f, 728.5f }, new[] { 0.0081f, -0.0028f }, ref got);
            ok &= Layout(Wrapped(Active, "Stormy", null), "wrappedNoGrade", new[] { weather, conditions, second, security }, new[] { 673.1f, 723.6f, 753.6f, 809f }, new[] { 0.0081f, -0.0014f, -0.0014f, -0.0259f }, ref got);

            VisorMoonCardModel wrapped = Wrapped(Active, "Stormy", "C");
            bool parallel = wrapped.Slope(VisorMoonCardPiece.ConditionsValue2) == wrapped.Slope(VisorMoonCardPiece.ConditionsValue)
                && Near(wrapped.BaselineY(VisorMoonCardPiece.ConditionsValue2, 484f) - wrapped.BaselineY(VisorMoonCardPiece.ConditionsValue, 484f), 30f, 0.01f);
            bool shared = true;
            foreach (VisorMoonCardModel model in new[] { Sample(Active, "Stormy", "C"), wrapped })
            {
                shared &= model.Slope(VisorMoonCardPiece.WeatherLabel) == model.Slope(VisorMoonCardPiece.WeatherValue)
                    && model.Slope(VisorMoonCardPiece.ConditionsLabel) == model.Slope(VisorMoonCardPiece.ConditionsValue)
                    && model.Slope(VisorMoonCardPiece.HazardLabel) == model.Slope(VisorMoonCardPiece.HazardValue)
                    && model.Slope(VisorMoonCardPiece.SecurityLabel) == model.Slope(VisorMoonCardPiece.SecurityValue)
                    && model.Slope(VisorMoonCardPiece.Number) == model.Slope(VisorMoonCardPiece.Name)
                    && model.BaselineY(VisorMoonCardPiece.HazardLabel, 700f) == model.BaselineY(VisorMoonCardPiece.HazardValue, 700f)
                    && model.BaselineY(VisorMoonCardPiece.SecurityLabel, 700f) == model.BaselineY(VisorMoonCardPiece.SecurityValue, 700f);
            }

            bool knots = Near(VisorMoonCardModel.SlopeAt(564.1f), 0.0272f, 1e-6f) && Near(VisorMoonCardModel.SlopeAt(605f), 0.0199f, 1e-6f) && Near(VisorMoonCardModel.SlopeAt(673.1f), 0.0081f, 1e-6f)
                && Near(VisorMoonCardModel.SlopeAt(723.6f), -0.0014f, 1e-6f) && Near(VisorMoonCardModel.SlopeAt(779f), -0.0173f, 1e-6f);
            assert(ok && parallel && shared && knots,
                $"MC-G2: the info rows flow at the picture's pitch (x 484, y/slope): the picture's card is 673.1 / 723.6 / 779, the usual card with a grade 673.1 / 723.6 / 774.1 / 829.5, a second conditions row 673.1 / 723.6 / 753.6 / 804.1 / 859.5 with the second row parallel to the first, no conditions with a grade 673.1 / 723.6 / 779, no weather 673.1 / 728.5; a row not printed takes no place; the slope is a function of the row's Y484 and a label and its value share a line (got{got}).");
        }

        // The second conditions row pushes the hazard row and the security line 30 px lower, and nothing else; it goes when the text shortens.
        private static void SecondRowMovesTheRowsBelow(Action<bool, string> assert)
        {
            VisorMoonCardModel one = Sample(Active, "Stormy", "C");
            VisorMoonCardModel two = Wrapped(Active, "Stormy", "C");
            VisorMoonCardPiece[] below = { VisorMoonCardPiece.HazardLabel, VisorMoonCardPiece.HazardValue, VisorMoonCardPiece.SecurityLabel, VisorMoonCardPiece.SecurityValue };
            VisorMoonCardPiece[] above = { VisorMoonCardPiece.Landing, VisorMoonCardPiece.Number, VisorMoonCardPiece.Name, VisorMoonCardPiece.WeatherLabel, VisorMoonCardPiece.WeatherValue,
                VisorMoonCardPiece.ConditionsLabel, VisorMoonCardPiece.ConditionsValue };
            bool moved = true;
            foreach (VisorMoonCardPiece piece in below)
                moved &= Near(two.BaselineY(piece, 484f) - one.BaselineY(piece, 484f), 30f, 0.01f);
            bool stayed = true;
            foreach (VisorMoonCardPiece piece in above)
                stayed &= Near(two.BaselineY(piece, 484f), one.BaselineY(piece, 484f), 1e-4f) && Near(two.Slope(piece), one.Slope(piece), 1e-6f);
            VisorMoonCardModel edge = Sample(Active, "Stormy", "C");
            edge.SetSummary("CONDITIONS: " + new string('a', 27));
            bool limit = Near(edge.BaselineY(VisorMoonCardPiece.HazardLabel, 484f), 774.1f, 0.01f);
            edge.SetSummary("CONDITIONS: " + new string('a', 28));
            bool pushed = Near(edge.BaselineY(VisorMoonCardPiece.HazardLabel, 484f), 804.1f, 0.01f);
            edge.SetSummary(Summary);
            bool back = Near(edge.BaselineY(VisorMoonCardPiece.HazardLabel, 484f), 774.1f, 0.01f) && Near(edge.BaselineY(VisorMoonCardPiece.SecurityLabel, 484f), 829.5f, 0.01f);
            assert(moved && stayed && limit && pushed && back,
                "MC-C3: a second conditions row puts the hazard row and the security line 30 px lower (y 804.1 and 859.5 against 774.1 and 829.5) and moves nothing above them; a text of exactly 27 characters adds none; the rows move back up when the text shortens.");
        }

        // The hazard label is a small label, the value the conditions' column at their cap and level, in ink whatever the weather and the security.
        private static void HazardLineHasItsOwnLook(Action<bool, string> assert)
        {
            var with = Sample(Active, "Stormy", "B");
            var without = Sample(Active, "Stormy");
            var noConditions = Sample(Active, "Stormy", "B");
            noConditions.SetSummary("FAUNA: Unknown");
            bool columns = Near(with.X(VisorMoonCardPiece.HazardLabel, Advance), 488f, 0.01f) && Near(with.X(VisorMoonCardPiece.HazardValue, Advance), 668f, 0.01f)
                && Near(with.X(VisorMoonCardPiece.HazardValue, 0.9f), 668f, 0.01f);
            bool look = Near(VisorMoonCardModel.Cap(VisorMoonCardPiece.HazardLabel), 13f, 1e-4f) && Near(VisorMoonCardModel.Spacing(VisorMoonCardPiece.HazardLabel), 4.34f, 1e-4f)
                && Near(with.Level(VisorMoonCardPiece.HazardLabel), 0.6f, 1e-4f) && Near(VisorMoonCardModel.Cap(VisorMoonCardPiece.HazardValue), 22f, 1e-4f)
                && Near(VisorMoonCardModel.Spacing(VisorMoonCardPiece.HazardValue), 2.17f, 1e-4f) && Near(with.Level(VisorMoonCardPiece.HazardValue), 0.92f, 1e-4f);
            bool ink = !with.Warning(VisorMoonCardPiece.HazardLabel) && !with.Warning(VisorMoonCardPiece.HazardValue) && with.Warning(VisorMoonCardPiece.WeatherValue) && with.Warning(VisorMoonCardPiece.SecurityValue)
                && !with.BoltShown(7 + 2 + 15 + 7) && with.BoltShown(7 + 2 + 15 + 7 + 1);
            bool stays = Near(without.X(VisorMoonCardPiece.ConditionsLabel, Advance), with.X(VisorMoonCardPiece.ConditionsLabel, Advance), 1e-4f)
                && Near(without.X(VisorMoonCardPiece.ConditionsValue, Advance), with.X(VisorMoonCardPiece.ConditionsValue, Advance), 1e-4f)
                && Near(noConditions.X(VisorMoonCardPiece.HazardLabel, Advance), 488f, 0.01f) && Near(noConditions.X(VisorMoonCardPiece.HazardValue, Advance), 668f, 0.01f)
                && noConditions.Text(VisorMoonCardPiece.ConditionsValue).Length == 0 && noConditions.Text(VisorMoonCardPiece.HazardValue) == "B";
            assert(columns && look && ink && stays,
                "MC-G6: the hazard label starts at x 488 (cap 13, spacing 4.34, level 0.6), the value at x 668 (cap 22, spacing 2.17, level 0.92); the grade never takes the warning colour and the bolt stays with the S of STORMY; the conditions and hazard columns are the same with or without each other.");
        }

        // The hazard pieces print after the conditions and before the security line, in the same 1.5 to 3.6 s budget; the caret follows them like any other piece.
        private static void HazardPrintsAfterTheConditions(Action<bool, string> assert)
        {
            var model = Sample(Active, "Stormy", "B");
            string at345 = Visible(model, 3.45f);
            string at36 = Visible(model, 3.6f);
            string at44 = Visible(model, 4.4f);
            const string upToConditions = "LANDING/41/EXPERIMENTATION/WEATHER/STORMY/CONDITIONS/ARID, THICK HAZE";
            bool ok = at345 == upToConditions + "/HA" && at36 == upToConditions + "/HAZARD/B" && at44 == at36 + "/FACILITY SECURITY:/ACTIVE"
                && model.Printed(2.55f) == 35 && model.Printed(3.45f) == 65 && model.Printed(3.6f) == 70 && model.Printed(4.4f) == 94;
            bool label = model.Caret(3.45f, Advance, out float lx, out float ly, out float lScale) && Near(lx, 520.09f, 0.5f) && Near(ly, 773.53f, 0.3f) && Near(lScale, 13f / 21.33f, 1e-3f);
            var plain = Sample(string.Empty, "Stormy", "B");
            bool value = plain.Printed(3.59f) == 70 && plain.Caret(3.59f, Advance, out float vx, out float vy, out float vScale)
                && Near(vx, 692.31f, 0.5f) && Near(vy, 770.79f, 0.3f) && Near(vScale, 22f / 21.33f, 1e-3f) && !plain.Caret(3.6f, Advance, out _, out _, out _);
            assert(ok && label && value,
                $"MC-G3: the hazard line prints after the conditions in the same budget: with grade B the 70 characters before the security line are all there at 3.6 s ('{at36}'), 35 at 2.55 s, HA of HAZARD at 3.45 s (65), all 94 at 4.4 s; the caret follows into the label (x 520.1, y 773.5 on the hazard row at 774.1) and stays after the B when the budget is spent exactly (x 692.3, y 770.8) (got {lx:0.0}, {ly:0.0}).");
        }

        // The rows converge to the right: where the widest values end (x 1240) each row's baseline clears the next printed row's cap top by this many px, for every layout, the second row included.
        private static void RowsConvergeWithoutTouching(Action<bool, string> assert)
        {
            VisorMoonCardPiece[] values = { VisorMoonCardPiece.WeatherValue, VisorMoonCardPiece.ConditionsValue, VisorMoonCardPiece.ConditionsValue2, VisorMoonCardPiece.HazardValue, VisorMoonCardPiece.SecurityValue };
            VisorMoonCardModel noConditions = Sample(Active, "Stormy", "B");
            noConditions.SetSummary("FAUNA: Unknown");
            VisorMoonCardModel[] layouts = { Sample(Active, "Stormy"), Sample(Active, "Stormy", "C"), Wrapped(Active, "Stormy", "C"), Wrapped(Active, "Stormy", null), noConditions, Sample(Active, null) };
            bool clear = true;
            float least = float.MaxValue;
            string got = string.Empty;
            foreach (VisorMoonCardModel model in layouts)
            {
                float layoutLeast = float.MaxValue;
                VisorMoonCardPiece upper = VisorMoonCardPiece.Landing;
                foreach (VisorMoonCardPiece value in values)
                {
                    if (model.Text(value).Length == 0)
                        continue;
                    if (upper != VisorMoonCardPiece.Landing)
                        layoutLeast = Math.Min(layoutLeast, model.BaselineY(value, VisorMoonCardModel.TextRight) - VisorMoonCardModel.Cap(value) - model.BaselineY(upper, VisorMoonCardModel.TextRight));
                    upper = value;
                }

                clear &= layoutLeast >= 6f;
                least = Math.Min(least, layoutLeast);
                got += $" {layoutLeast:0.0}";
            }

            assert(clear,
                $"MC-G4: at x {VisorMoonCardModel.TextRight:0}, where the widest values end, each row's baseline clears the next printed row's cap top by at least 6 px in all six layouts (picture, usual, two conditions rows with and without a grade, no conditions, no weather); the least per layout are{got}, the least of all {least:0.0}.");
        }

        // The STORMY bolt's dark edge, the outermost outline that carries ink (the glow beyond it is at 11.8 % alpha or less): its lower right boundary runs through vertices 15, 19 and 23 of the baked
        // `moon-card-weather-bolt` mesh of runtime-assets/source/ui-themes/mesh/Immersive/moon-card.fbx (SHA-256 11b3ab6d96b2ec7649e22e4618915c0ebc1c604faf5085271180a94bbfb9cf4b), in frame px: x is the
        // mesh's x negated by the import, y the mesh's y negated. The conditions value starts at x 668, under the bolt's right half, so its cap box is checked from there to the outline's last point.
        private static readonly float[][] BoltEdge = { new[] { 662.957f, 683.370f }, new[] { 672.421f, 672.562f }, new[] { 681.726f, 661.961f } };

        private static void ConditionsStayClearOfTheBolt(Action<bool, string> assert)
        {
            var model = Sample(Active, "Stormy", "B");
            float start = model.X(VisorMoonCardPiece.ConditionsValue, Advance);
            float least = float.MaxValue;
            float atX = start;
            for (float x = start; x <= BoltEdge[2][0]; x += 0.5f)
            {
                float[] a = x <= BoltEdge[1][0] ? BoltEdge[0] : BoltEdge[1];
                float[] b = x <= BoltEdge[1][0] ? BoltEdge[1] : BoltEdge[2];
                float edge = a[1] + (b[1] - a[1]) * (x - a[0]) / (b[0] - a[0]);
                float gap = model.BaselineY(VisorMoonCardPiece.ConditionsValue, x) - VisorMoonCardModel.Cap(VisorMoonCardPiece.ConditionsValue) - edge;
                if (gap < least)
                {
                    least = gap;
                    atX = x;
                }
            }

            assert(Near(start, 668f, 0.01f) && Near(model.BaselineY(VisorMoonCardPiece.ConditionsValue, 484f), 723.6f, 0.01f) && least >= 6f,
                $"MC-G5: with CONDITIONS at y 723.6 the conditions value's cap box clears the STORMY bolt's dark-edge outline by at least 6 px, as the card's own rows do (least {least:0.0} px at x {atX:0.0}).");
        }

        private static void PrintSpendsOneBudgetInPieceOrder(Action<bool, string> assert)
        {
            var model = Sample(Active, "Stormy");
            string at15 = Visible(model, 1.5f);
            string at16 = Visible(model, 1.6f);
            string at20 = Visible(model, 2.0f);
            string at30 = Visible(model, 3.0f);
            string at36 = Visible(model, 3.6f);
            string at44 = Visible(model, 4.4f);
            bool ok = at15.Length == 0 && at16 == "LAN" && at20 == "LANDING/41/EXPERI"
                && at30 == "LANDING/41/EXPERIMENTATION/WEATHER/STORMY/CONDITIO"
                && at36 == "LANDING/41/EXPERIMENTATION/WEATHER/STORMY/CONDITIONS/ARID, THICK HAZE"
                && at44 == at36 + "/FACILITY SECURITY:/ACTIVE"
                && model.Printed(1.6f) == 3 && model.Printed(2.0f) == 15 && model.Printed(3.0f) == 45 && model.Printed(3.6f) == 63 && model.Printed(4.4f) == 87;
            assert(ok, $"MC-T1: nothing prints at 1.5 s, LAN at 1.60 s, LANDING 41 and EXPERI (15 characters) at 2.00 s, CONDITIO (45) at 3.00 s, all 63 at 3.60 s with no security character and all 87 at 4.40 s (got '{at16}', '{at20}', '{at30}', '{at36}', '{at44}').");
        }

        private static void PrintEndsAtItsWindow(Action<bool, string> assert)
        {
            var plain = Sample(string.Empty, "Stormy");
            var secured = Sample(Inactive, "Stormy");
            bool plainEnds = plain.Printed(3.6f) == 63 && plain.Printed(3.8f) == 63 && plain.Printed(10f) == 63 && plain.Shown(VisorMoonCardPiece.SecurityLabel, plain.Printed(10f)) == 0;
            bool securedEnds = secured.Printed(3.6f) == 63 && secured.Printed(4.0f) == 63 + 13 && secured.Printed(4.4f) == 63 + 26 && secured.Printed(10f) == 63 + 26;
            assert(plainEnds && securedEnds,
                "MC-T2: with no security line the print stops at 63 characters at 3.6 s and nothing follows; with one the line prints over 3.6 to 4.4 s (INACTIVE: 26 characters, half of them at 4.0 s).");
        }

        // The print is a share of the budget, not a rate: the same window for the fullest card the limits allow (164 characters before the security line, see MC-R1).
        private static void LongerTextPrintsOverTheSameWindow(Action<bool, string> assert)
        {
            VisorMoonCardModel model = Fullest();
            bool ok = model.Printed(1.5f) == 0 && model.Printed(2.55f) == 82 && model.Printed(3.6f) == 164
                && model.Printed(1.6f) == 8 && model.Printed(3.0f) == 117 && model.Printed(4.4f) == 188;
            assert(ok, $"MC-T3: 164 characters before the security line, the most the limits allow, print over the same 1.5 to 3.6 s: 8 at 1.6 s, 82 at 2.55 s, 117 at 3.0 s, all at 3.6 s, and 188 with the security line at 4.4 s (got {model.Printed(1.6f)}, {model.Printed(2.55f)}, {model.Printed(3.0f)}, {model.Printed(3.6f)}, {model.Printed(4.4f)}).");
        }

        private static void TurnEasesOutFromMinusSixteen(Action<bool, string> assert)
        {
            bool ends = Near(VisorMoonCardModel.TurnDegrees(0f), -16f, 1e-4f) && Near(VisorMoonCardModel.TurnDegrees(0.2f), -16f, 1e-4f)
                && Near(VisorMoonCardModel.TurnDegrees(1.3f), 0f, 1e-3f) && Near(VisorMoonCardModel.TurnDegrees(5f), 0f, 1e-4f);
            bool early = VisorMoonCardModel.TurnDegrees(0.5f) > -8f; // eased out: over half the angle is gone by 0.5 s
            bool monotonic = true;
            float last = VisorMoonCardModel.TurnDegrees(0f);
            for (int i = 1; i <= 160; i++)
            {
                float degrees = VisorMoonCardModel.TurnDegrees(i * 0.01f);
                monotonic &= degrees >= last - 1e-5f;
                last = degrees;
            }

            assert(ends && early && monotonic,
                $"MC-M1: the globe stands at -16 degrees until 0.2 s and is at 0 from 1.3 s; it eases out, so over half the angle is gone by 0.5 s (got {VisorMoonCardModel.TurnDegrees(0.5f):0.0}), and it never turns back.");
        }

        // The run's end in frame px is 212.51 + value * 763.52 (the mark's end to x 976.03); the clip's frames: 529 at 1.33 s (frame 40), 641 at 1.40, 808 at 1.50, 975 at 1.60.
        private static void LeaderRunsFromTheMarkToItsEnd(Action<bool, string> assert)
        {
            float[] times = { 40f / 30f, 1.4f, 1.5f };
            float[] ends = { 529f, 641f, 808f };
            bool run = true;
            string got = string.Empty;
            for (int i = 0; i < times.Length; i++)
            {
                float x = 212.51f + VisorMoonCardModel.LeaderValue(times[i]) * 763.52f;
                run &= Near(x, ends[i], 3f);
                got += $" {x:0.0}";
            }

            bool before = VisorMoonCardModel.LeaderValue(0f) == 0f && VisorMoonCardModel.LeaderValue(1f) == 0f && VisorMoonCardModel.LeaderValue(1.3f) == 0f;
            float slanted = 212.51f + VisorMoonCardModel.LeaderValue(1.301f) * 763.52f; // the elbow at x 474.96 shows whole at once
            bool whole = slanted >= 474.9f && slanted < 480f;
            bool done = Near(212.51f + VisorMoonCardModel.LeaderValue(1.6f) * 763.52f, 975f, 1.5f) && Near(VisorMoonCardModel.LeaderValue(2f), 1f, 1e-4f);
            assert(run && before && whole && done,
                $"MC-M2: the leader is absent until 1.3 s, the slanted part to the elbow (x 474.96) appears whole just after, and the level run ends at x 529, 641 and 808 at frames 40, 42 and 45 (within 3 px) and at 976 from 1.6 s (got{got}, elbow {slanted:0.0}).");
        }

        private static void RimAndWiresFadeIn(Action<bool, string> assert)
        {
            bool rim = Near(VisorMoonCardModel.RimLevel(0f), 0f, 1e-4f) && Near(VisorMoonCardModel.RimLevel(0.175f), 0.5f, 0.01f)
                && Near(VisorMoonCardModel.RimLevel(0.35f), 1f, 1e-4f) && Near(VisorMoonCardModel.RimLevel(3f), 1f, 1e-4f);
            bool wires = Near(VisorMoonCardModel.WireLevel(0.2f), 0f, 1e-4f) && Near(VisorMoonCardModel.WireLevel(0.1f), 0f, 1e-4f)
                && Near(VisorMoonCardModel.WireLevel(0.45f), 0.5f, 0.01f) && Near(VisorMoonCardModel.WireLevel(0.7f), 1f, 1e-4f) && Near(VisorMoonCardModel.WireLevel(3f), 1f, 1e-4f);
            assert(rim && wires, "MC-M3: the rim fades in evenly over 0 to 0.35 s; the wires and the landing mark over 0.2 to 0.7 s.");
        }

        private static void CardFadesOutOnHide(Action<bool, string> assert)
        {
            bool ok = Near(VisorMoonCardModel.FadeOut(0f), 1f, 1e-4f) && Near(VisorMoonCardModel.FadeOut(0.125f), 0.5f, 1e-4f)
                && VisorMoonCardModel.FadeOut(0.25f) == 0f && VisorMoonCardModel.FadeOut(2f) == 0f && Near(VisorMoonCardModel.FadeOutSeconds, 0.25f, 1e-6f);
            assert(ok, "MC-M4: after the Hide cue the card is whole at once, half there at 0.125 s and gone at 0.25 s, evenly.");
        }

        // The clip: after the L of LANDING the caret's left edge is at frame x 636.7.
        private static void CaretFollowsThePrintHead(Action<bool, string> assert)
        {
            var model = Sample(Active, "Stormy");
            bool before = !model.Caret(0f, Advance, out _, out _, out _) && !model.Caret(1.5f, Advance, out _, out _, out _);
            bool afterL = model.Caret(1.53f, Advance, out float x, out float y, out _) && model.Printed(1.53f) == 1;
            bool place = afterL && Near(x, 636.7f, 1f) && Near(y, 568.3f, 0.3f);
            bool afterNumber = model.Caret(1.77f, Advance, out float nx, out float ny, out _) && model.Printed(1.77f) == 8
                && Near(nx, 544.4f, 0.5f) && Near(ny, 606.2f, 0.3f);
            bool inName = model.Caret(2.0f, Advance, out float mx, out float my, out _) && Near(mx, 790.2f, 0.5f) && Near(my, 611.1f, 0.3f);
            bool inSecurity = model.Caret(3.7f, Advance, out float sx, out float sy, out _) && model.Printed(3.7f) == 66 && Near(sx, 535.6f, 0.5f) && Near(sy, 778.2f, 0.3f);
            assert(before && place && afterNumber && inName && inSecurity,
                $"MC-A1: no caret before the first character; after the L of LANDING its left edge is at x 636.7 on that line's baseline (y 568.3); it follows the head into the number (544.4), the name (790.2) and the security label (535.6, y 778.2 on the security row at 779) (got {x:0.0}, {y:0.0}).");
        }

        private static void CaretHeightFollowsThePiece(Action<bool, string> assert)
        {
            var model = Sample(Active, "Stormy");
            model.Caret(1.53f, Advance, out _, out _, out float label);
            model.Caret(1.77f, Advance, out _, out _, out float number);
            model.Caret(2.0f, Advance, out _, out _, out float name);
            model.Caret(3.59f, Advance, out _, out _, out float value);
            assert(Near(label, 13f / 21.33f, 1e-3f) && Near(number, 22f / 21.33f, 1e-3f) && Near(name, 22f / 21.33f, 1e-3f) && Near(value, 22f / 21.33f, 1e-3f),
                $"MC-A2: the caret is 13 px tall on the small labels and 22 on the values, the name and the number (scales {label:0.000}, {number:0.000}, {name:0.000}, {value:0.000} of the 21.33 mesh).");
        }

        // Printed 7 is exactly LANDING: the caret stays after its G; printed 63 is the conditions' last letter, the caret after it.
        private static void CaretStaysAfterACompletePiece(Action<bool, string> assert)
        {
            var model = Sample(Active, "Stormy");
            bool lit = model.Caret(1.7333f, Advance, out float x, out float y, out float scale);
            bool landing = lit && model.Printed(1.7333f) == 7 && Near(x, 736.4f, 1f) && Near(y, 571f, 0.3f) && Near(scale, 13f / 21.33f, 1e-3f);
            bool conditionsLit = model.Caret(3.59f, Advance, out float cx, out float cy, out _);
            bool conditions = conditionsLit && model.Printed(3.59f) == 63 && Near(cx, 1008.5f, 1f) && Near(cy, 722.9f, 0.3f);
            assert(landing && conditions,
                $"MC-A3: when a piece is complete and the budget is spent exactly the caret stays after it: after LANDING at x 736.4 (not at the number), after the conditions at x 1008.5 on their line (y 722.9 on the row at 723.6) (got {x:0.0}, {cx:0.0}, {cy:0.0}).");
        }

        private static void CaretGoesWhenThePrintEnds(Action<bool, string> assert)
        {
            var plain = Sample(string.Empty, "Stormy");
            var secured = Sample(Active, "Stormy");
            bool plainEnds = plain.Caret(3.59f, Advance, out _, out _, out _) && !plain.Caret(3.6f, Advance, out _, out _, out _) && !plain.Caret(6f, Advance, out _, out _, out _);
            bool securedEnds = secured.Caret(4.39f, Advance, out _, out _, out _) && !secured.Caret(4.4f, Advance, out _, out _, out _) && !secured.Caret(6f, Advance, out _, out _, out _);
            assert(plainEnds && securedEnds, "MC-A4: the caret is gone from 3.6 s with no security line and from 4.4 s with one, and stays gone.");
        }

        // The card with two conditions rows prints 99 characters before the security line (the dropped space is not one): LANDING 7, 41, EXPERIMENTATION 15, WEATHER 7, STORMY 6, CONDITIONS 10, the rows of 21 and 24, HAZARD 6, B.
        // Printed 68 is the first row's last letter: the caret stays after it; 69 is the second row's first letter: the caret is at the second row's start; 92 is the second row's last letter.
        private static void CaretCrossesToTheSecondRow(Action<bool, string> assert)
        {
            VisorMoonCardModel model = Wrapped(Active, "Stormy", "B");
            bool budget = model.Printed(3.6f) == 99 && model.Printed(10f) == 123 && model.Text(VisorMoonCardPiece.ConditionsValue).Length == 21 && model.Text(VisorMoonCardPiece.ConditionsValue2).Length == 24;
            float t68 = TimeFor(model, 68);
            float t69 = TimeFor(model, 69);
            float t92 = TimeFor(model, 92);
            float t94 = TimeFor(model, 94);
            bool litA = model.Caret(t68, Advance, out float ax, out float ay, out float aScale);
            bool litB = model.Caret(t69, Advance, out float bx, out float by, out float bScale);
            bool litC = model.Caret(t92, Advance, out float cx, out float cy, out _);
            bool litD = model.Caret(t94, Advance, out float dx, out float dy, out _);
            bool endOfFirst = litA && model.Printed(t68) == 68 && Near(ax, 1113.94f, 0.5f) && Near(ay, 722.72f, 0.3f) && Near(aScale, 22f / 21.33f, 1e-3f)
                && Visible(model, t68).EndsWith("/CONDITIONS/HUMID. ROUGH TERRAIN.", StringComparison.Ordinal);
            bool startOfSecond = litB && model.Printed(t69) == 69 && Near(bx, 692.31f, 0.5f) && Near(by, 753.31f, 0.3f) && Near(bScale, 22f / 21.33f, 1e-3f)
                && Visible(model, t69).EndsWith("/HUMID. ROUGH TERRAIN./T", StringComparison.Ordinal);
            bool endOfSecond = litC && model.Printed(t92) == 92 && Near(cx, 1177.18f, 0.5f) && Near(cy, 752.63f, 0.3f)
                && Visible(model, t92).EndsWith("/TEEMING WITH PLANT-LIFE.", StringComparison.Ordinal);
            bool hazard = litD && model.Printed(t94) == 94 && Near(dx, 520.09f, 0.5f) && Near(dy, 803.22f, 0.3f);
            assert(budget && endOfFirst && startOfSecond && endOfSecond && hazard,
                $"MC-A5: the two-row card prints 99 characters before the security line, the dropped space not one of them; the one caret stays after the first row's last letter (x 1113.9, y 722.7), continues at the second row's start (x 692.3, y 753.3 on the row 30 lower) and stays after its last letter (x 1177.2, y 752.6); the hazard label follows on its pushed row (x 520.1, y 803.2) (got {ax:0.0},{ay:0.0}; {bx:0.0},{by:0.0}; {cx:0.0},{cy:0.0}; {dx:0.0},{dy:0.0}).");
        }

        // A completed piece that ends in the single-glyph ellipsis puts the caret CaretGap past the ellipsis's ink (the cell's end plus 0.42 cap), so the caret does not sit on the last dot;
        // a whole piece and the '...' fallback keep it CaretGap past the cell. The caret's right edge (x plus the caret mesh's halo) stays inside the cover box.
        private static void CaretClearsAnEllipsis(Action<bool, string> assert)
        {
            VisorMoonCardModel name = Card(new string('a', 27), Summary, "Clear", null, Active);
            VisorMoonCardModel weather = Card("41 Experimentation", Summary, new string('a', 28), null, Active);
            VisorMoonCardModel second = Card("41 Experimentation", "CONDITIONS: " + new string('a', 27) + " " + new string('b', 28), "Clear", null, Active);
            VisorMoonCardModel hazard = Card("41 Experimentation", Summary, "Clear", new string('a', 28), Active);
            VisorMoonCardModel whole = Card("41 Experimentation", Summary, "Clear", new string('a', 27), Active);
            VisorMoonCardModel dots = Card("41 Experimentation", Summary, "Clear", new string('a', 28), Active);
            dots.SetEllipsis("...");

            bool litName = CaretAfter(name, VisorMoonCardPiece.Name, out float nameX, out float nameY);
            bool litWeather = CaretAfter(weather, VisorMoonCardPiece.WeatherValue, out float weatherX, out float weatherY);
            bool litSecond = CaretAfter(second, VisorMoonCardPiece.ConditionsValue2, out float secondX, out float secondY);
            bool litHazard = CaretAfter(hazard, VisorMoonCardPiece.HazardValue, out float hazardX, out float hazardY);
            bool litWhole = CaretAfter(whole, VisorMoonCardPiece.HazardValue, out float wholeX, out float wholeY);
            bool litDots = CaretAfter(dots, VisorMoonCardPiece.HazardValue, out float dotsX, out float dotsY);
            bool cutTexts = name.Text(VisorMoonCardPiece.Name) == new string('A', 25) + "\u2026" && weather.Text(VisorMoonCardPiece.WeatherValue) == new string('A', 25) + "\u2026"
                && second.Text(VisorMoonCardPiece.ConditionsValue2) == new string('B', 25) + "\u2026" && hazard.Text(VisorMoonCardPiece.HazardValue) == new string('A', 25) + "\u2026"
                && whole.Text(VisorMoonCardPiece.HazardValue) == new string('A', 27) && dots.Text(VisorMoonCardPiece.HazardValue) == new string('A', 24) + "...";
            bool past = litName && litWeather && litSecond && litHazard
                && Near(nameX, 1244.16f, 0.05f) && Near(nameY, 620.13f, 0.3f)
                && Near(weatherX, 1228.58f, 0.05f) && Near(weatherY, 679.13f, 0.3f)
                && Near(secondX, 1228.58f, 0.05f) && Near(secondY, 752.56f, 0.3f)
                && Near(hazardX, 1228.58f, 0.05f) && Near(hazardY, 762.27f, 0.3f);
            bool cell = litWhole && litDots && Near(wholeX, 1240.42f, 0.05f) && Near(wholeY, 762.08f, 0.3f) && Near(dotsX, 1240.42f, 0.05f) && Near(dotsY, 762.08f, 0.3f);
            float widest = Math.Max(Math.Max(nameX, weatherX), Math.Max(Math.Max(secondX, hazardX), Math.Max(wholeX, dotsX))) + VisorMoonCardModel.CaretRight;
            assert(cutTexts && past && cell && widest <= VisorMoonCardModel.CoverRight,
                $"MC-A6: after a cut piece that ends in the ellipsis the caret starts 5.4 px past the ellipsis's ink, 0.42 cap past its cell: x 1244.2 after a cut name, 1228.6 after a cut weather word, second conditions row and grade (got {nameX:0.0}, {weatherX:0.0}, {secondX:0.0}, {hazardX:0.0}); after a whole grade of 27 and after a '...' cut it is past the cell, x 1240.4 (got {wholeX:0.0}, {dotsX:0.0}); the widest caret's right edge is x {widest:0.0}, inside the cover box's {VisorMoonCardModel.CoverRight:0}.");
        }

        // The pictures' lines: the number's baseline is 605 at x 484, the security line's 779 there and 770.5 at x 976; the name falls about 4 px along each half of its length (x 618.1 to 1044.5).
        private static void LinesFallAlongTheirSlopes(Action<bool, string> assert)
        {
            var model = Sample(Active, "Stormy");
            bool number = Near(model.BaselineY(VisorMoonCardPiece.Number, 484f), 605f, 0.05f);
            bool security = Near(model.BaselineY(VisorMoonCardPiece.SecurityLabel, 484f), 779f, 0.05f)
                && Near(model.BaselineY(VisorMoonCardPiece.SecurityLabel, 976f), 770.5f, 0.3f);
            float start = model.BaselineY(VisorMoonCardPiece.Name, 618.1f);
            float middle = model.BaselineY(VisorMoonCardPiece.Name, 831.3f);
            float end = model.BaselineY(VisorMoonCardPiece.Name, 1044.5f);
            bool name = Near(start, 607.7f, 0.3f) && Near(middle - start, 4.2f, 0.3f) && Near(end - middle, 4.2f, 0.3f);
            bool landing = Near(model.BaselineY(VisorMoonCardPiece.Landing, 620.3f), 567.8f, 0.3f);
            bool weather = Near(model.BaselineY(VisorMoonCardPiece.WeatherLabel, 488f), 673.1f, 0.1f)
                && model.Slope(VisorMoonCardPiece.WeatherValue) > 0f && model.Slope(VisorMoonCardPiece.ConditionsValue) < 0f;
            assert(number && security && name && landing && weather,
                $"MC-L1: the number's baseline is 605 at x 484; the security line's 779 there and 770.5 at x 976 on the picture's card; the name's 607.7 at its start and 4.2 px lower along each half of its length; LANDING's 567.8 at its start (got {start:0.0}, {middle:0.0}, {end:0.0}).");
        }

        private static void PiecesStartAtTheirPlaces(Action<bool, string> assert)
        {
            var model = Sample(Active, "Stormy");
            float[] expected = { 620.3f, 484f, 618.1f, 488f, 687.5f, 488f, 668f, 668f, 488f, 668f };
            bool places = true;
            string got = string.Empty;
            for (int i = 0; i < expected.Length; i++)
            {
                float x = model.X((VisorMoonCardPiece)i, Advance);
                places &= Near(x, expected[i], 0.01f);
                got += $" {x:0.0}";
            }

            var numberless = new VisorMoonCardModel();
            numberless.SetHeader("Gordion");
            bool bare = Near(numberless.X(VisorMoonCardPiece.Name, Advance), 484f, 0.01f)
                && Near(numberless.X(VisorMoonCardPiece.Number, Advance), 484f, 0.01f)
                && Near(numberless.BaselineY(VisorMoonCardPiece.Name, 484f), 605f, 0.05f);
            assert(places && bare,
                $"MC-L2: the pieces start at x 620.3, 484, 618.1, 488, 687.5 (a storm's value), 488, 668 (the conditions' two rows), 488 and 668 (the hazard); a name with no number starts at x 484 on the number's line (got{got}).");
        }

        // FACILITY SECURITY: is 18 letters of cap 13 and spacing 4.34: 274.9 px wide at the measured advance, so the value starts 19.5 px after 488 + 274.9.
        private static void SecurityValueFollowsItsLabel(Action<bool, string> assert)
        {
            var active = Sample(Active, "Stormy");
            var inactive = Sample(Inactive, "Stormy");
            float at = active.X(VisorMoonCardPiece.SecurityValue, Advance);
            float wider = active.X(VisorMoonCardPiece.SecurityValue, 0.9f);
            bool ok = Near(at, 782.4f, 0.3f) && Near(inactive.X(VisorMoonCardPiece.SecurityValue, Advance), at, 0.01f)
                && Near(wider - at, 18f * 13f * (0.9f - Advance), 0.05f);
            assert(ok, $"MC-L3: the security value starts 19.5 px after the label's measured end (x 782.4 at advance 0.8596, {wider:0.0} at 0.9), the same for ACTIVE and INACTIVE.");
        }

        // The picture's two-digit number ends at x 594.02 (484 + 2 * 0.8596 * 64): LANDING starts 26.28 px and the name 24.08 px right of it. A third digit moves both
        // by its width (55.01 px) and the name loses the letters that costs: the limit is the room to x 1240 (19 glyphs, MC-N1).
        private static void ThreeDigitNumbersMoveTheColumn(Action<bool, string> assert)
        {
            const float digit = Advance * 64f;
            var two = Sample(Active, "Stormy");
            var one = WithHeader("5 Embrion");
            bool twoDigits = Near(two.X(VisorMoonCardPiece.Landing, Advance), 620.3f, 1e-3f) && Near(two.X(VisorMoonCardPiece.Name, Advance), 618.1f, 1e-3f)
                && two.Text(VisorMoonCardPiece.Name) == "EXPERIMENTATION"
                && Near(one.X(VisorMoonCardPiece.Landing, Advance), 620.3f, 1e-3f) && Near(one.X(VisorMoonCardPiece.Name, Advance), 618.1f, 1e-3f);

            var three = WithHeader("220 Assurance");
            float end = 484f + 3f * digit;
            float landingGap = three.X(VisorMoonCardPiece.Landing, Advance) - end;
            float nameGap = three.X(VisorMoonCardPiece.Name, Advance) - end;
            bool moved = Near(landingGap, 26.28f, 0.05f) && Near(nameGap, 24.08f, 0.05f) && three.Text(VisorMoonCardPiece.Name) == "ASSURANCE"
                && Near(three.X(VisorMoonCardPiece.WeatherLabel, Advance), 488f, 1e-3f) && Near(three.X(VisorMoonCardPiece.ConditionsValue, Advance), 668f, 1e-3f);

            three.SetHeader("220 Experimentation");
            string kept = three.Text(VisorMoonCardPiece.Name);
            float nameEnd = three.X(VisorMoonCardPiece.Name, Advance) + kept.Length * Advance * 26f + (kept.Length - 1) * 6.51f;
            bool whole = kept == "EXPERIMENTATION" && nameEnd <= VisorMoonCardModel.TextRight;

            var huge = WithHeader("123456789012 Experimentation");
            bool floor = huge.Text(VisorMoonCardPiece.Name) == "EXP\u2026" && huge.GlyphLimit(VisorMoonCardPiece.Name) == VisorMoonCardModel.MinNameGlyphs;
            assert(twoDigits && moved && whole && floor,
                $"MC-L5: one and two digits leave LANDING at x 620.3 and the name at 618.1; '220 Assurance' starts them {landingGap:0.00} and {nameGap:0.00} px right of the number's end (the 41's gaps 26.28 and 24.08) with the name whole and the weather and conditions columns still; '220 Experimentation' stays whole and ends at x {nameEnd:0.0}, not past 1240; a 12-digit number leaves the name 4 glyphs.");
        }

        private static void SizesAndLevelsAreThePictures(Action<bool, string> assert)
        {
            float[] caps = { 13f, 64f, 26f, 13f, 22f, 13f, 22f, 22f, 13f, 22f, 13f, 22f };
            float[] spacings = { 5.42f, 0f, 6.51f, 4.34f, 2.17f, 4.34f, 2.17f, 2.17f, 4.34f, 2.17f, 4.34f, 2.17f };
            float[] levels = { 0.6f, 1f, 1f, 0.6f, 1f, 0.6f, 0.92f, 0.92f, 0.6f, 0.92f, 0.6f, 1f };
            bool all = caps.Length == VisorMoonCardModel.PieceCount;
            for (int i = 0; i < caps.Length; i++)
            {
                var piece = (VisorMoonCardPiece)i;
                var model = Sample(Active, "Stormy", "B");
                all &= Near(VisorMoonCardModel.Cap(piece), caps[i], 1e-4f) && Near(VisorMoonCardModel.Spacing(piece), spacings[i], 1e-4f) && Near(model.Level(piece), levels[i], 1e-4f);
            }

            assert(all, "MC-L4: caps 13, 64, 26 and 13 then 22 for the values (the conditions' second row too), spacings 5.42, 0, 6.51, 4.34 and 2.17, levels 0.6 on the small labels, 1 on the number, name and values and 0.92 on the conditions' rows and the hazard grade, for the twelve pieces.");
        }

        // Measures the rim mesh's outer bound, halo included (centre +- RimRadius, one frame px per mesh unit; perspective is unproven until a capture), the text's right limit (x 1240) with the caret after its last glyph
        // (the gap and the caret mesh's outer bound, halo included), and the two-row card's security line (Y484 859.5) with the room below its baseline that the box keeps below the picture's line (31 px).
        private static void CoverHoldsTheGlobeAndTheText(Action<bool, string> assert)
        {
            float left = VisorMoonCardModel.GlobeX - VisorMoonCardModel.RimRadius;
            float right = VisorMoonCardModel.GlobeX + VisorMoonCardModel.RimRadius;
            float top = VisorMoonCardModel.GlobeY - VisorMoonCardModel.RimRadius;
            float bottom = VisorMoonCardModel.GlobeY + VisorMoonCardModel.RimRadius;
            float ink = VisorMoonCardModel.TextRight + VisorMoonCardModel.CaretGap + VisorMoonCardModel.CaretRight;
            float security = Wrapped(Active, "Stormy", "C").BaselineY(VisorMoonCardPiece.SecurityLabel, 488f);
            assert(VisorMoonCardModel.CoverLeft <= left && VisorMoonCardModel.CoverTop <= top && VisorMoonCardModel.CoverBottom >= bottom
                && VisorMoonCardModel.CoverRight >= ink && VisorMoonCardModel.CoverBottom >= security + 31f,
                $"MC-V1: the light's cover box (x {VisorMoonCardModel.CoverLeft:0} to {VisorMoonCardModel.CoverRight:0}, y {VisorMoonCardModel.CoverTop:0} to {VisorMoonCardModel.CoverBottom:0}) holds the rim's halo (x {left:0.0} to {right:0.0}, y {top:0.0} to {bottom:0.0}), the text to x 1240 with the caret's halo after it (x {ink:0.0}) and the tallest card's security line (baseline y {security:0.0}) with 31 px below it.");
        }

        // Measures the card's lowest ink line: the security label's baseline at its left end (the usual card's 829.4, the tallest's 859.3), under the globe mesh's bound (centre y plus its outer radius, 783.8). It is not the rim: the rim mesh
        // reaches y 793.6 (centre y plus RimRadius) as a halo at 5.9 % alpha or less; the cover box's bottom is the light's box, not a line. The chat's highest line is the top of its top row,
        // at the right end of the row limit (the lines rise to the right), a cap above the baseline; the chat is fullest with the typed row under four messages.
        private static void CardClearsTheChat(Action<bool, string> assert)
        {
            const float usualFloor = 230f, tallestFloor = 200f;
            float globeBottom = VisorMoonCardModel.GlobeY + VisorMoonCardModel.GlobeRadius;
            float usualBottom = Math.Max(globeBottom, Sample(Active, "Stormy", "C").BaselineY(VisorMoonCardPiece.SecurityLabel, 488f));
            float tallestBottom = Math.Max(globeBottom, Wrapped(Active, "Stormy", "C").BaselineY(VisorMoonCardPiece.SecurityLabel, 488f));
            string gaps = string.Empty;
            for (int messages = 0; messages <= VisorChatModel.MaxRows; messages++)
                gaps += $" {ChatTop(messages) - tallestBottom:0.0}";

            float chatTop = ChatTop(VisorChatModel.MaxRows);
            float usualGap = chatTop - usualBottom;
            float tallestGap = chatTop - tallestBottom;
            assert(usualGap >= usualFloor && tallestGap >= tallestFloor && tallestBottom < VisorMoonCardModel.CoverBottom,
                $"MC-V2: the card's lowest ink line (the security label's baseline, y {usualBottom:0.0} on the usual card and {tallestBottom:0.0} on the tallest; the light's cover box ends at {VisorMoonCardModel.CoverBottom:0}) leaves at least {usualFloor:0} px of clear view above the chat's top line in its fullest state (the typed row under four messages, top row at y {chatTop:0.0}) on the usual card, {usualGap:0.0}, and at least {tallestFloor:0} on the tallest, {tallestGap:0.0}; with 0 to 4 messages the tallest card's gaps are{gaps}.");
        }

        // The top of the highest chat line with the typed row under this many messages: the top row's baseline at the row limit's right end, less the text cap.
        private static float ChatTop(int messages) =>
            VisorChatModel.BaselineY(messages, VisorChatModel.TextStart + VisorChatModel.RowLimit) - VisorChatModel.TextCap;

        // ------------------------------------------------------------------------------------------------------ helpers

        // The card of the approved clip: no hazard grade unless asked for.
        private static VisorMoonCardModel Sample(string security, string weather, string risk = null) =>
            Card("41 Experimentation", Summary, weather, risk, security);

        // The same card with the conditions long enough for a second row.
        private static VisorMoonCardModel Wrapped(string security, string weather, string risk) =>
            Card("41 Experimentation", WrapSummary, weather, risk, security);

        // The fullest card the limits allow: a name of 26 glyphs with no number, a weather word and a grade of 27, two conditions rows of 27 and the ACTIVE line.
        private static VisorMoonCardModel Fullest() =>
            Card(new string('n', 26), "CONDITIONS: " + new string('c', 27) + " " + new string('d', 27), new string('w', 27), new string('h', 27), Active);

        private static VisorMoonCardModel Card(string header, string summary, string weather, string risk, string security)
        {
            var model = new VisorMoonCardModel();
            model.SetAdvance(Advance);
            model.SetHeader(header);
            model.SetSummary(summary);
            model.SetWeather(weather);
            model.SetRisk(risk);
            model.SetSecurity(security);
            return model;
        }

        private static VisorMoonCardModel WithHeader(string header)
        {
            var model = new VisorMoonCardModel();
            model.SetAdvance(Advance);
            model.SetHeader(header);
            return model;
        }

        private static bool Header(string header, string number, string name, ref string got)
        {
            var model = new VisorMoonCardModel();
            model.SetHeader(header);
            bool ok = model.Text(VisorMoonCardPiece.Number) == number && model.Text(VisorMoonCardPiece.Name) == name;
            got += $" '{header}'->'{model.Text(VisorMoonCardPiece.Number)}'+'{model.Text(VisorMoonCardPiece.Name)}'";
            return ok;
        }

        // The header's name as printed, and that its ink, the ellipsis's overhang included, ends by the text's right limit.
        private static bool NameCut(string header, string expected, ref string got)
        {
            VisorMoonCardModel model = WithHeader(header);
            string text = model.Text(VisorMoonCardPiece.Name);
            float end = model.X(VisorMoonCardPiece.Name, Advance) + text.Length * Advance * 26f + (text.Length - 1) * 6.51f + Overhang(text, 26f);
            got += $" '{text}'->{end:0.0}";
            return text == expected && end <= VisorMoonCardModel.TextRight + 0.01f;
        }

        // How far a text's last glyph's ink reaches past its cell: the single-glyph ellipsis's overhang.
        private static float Overhang(string text, float cap) =>
            text.EndsWith("\u2026", StringComparison.Ordinal) ? ImmersiveStyle.EllipsisOverhangPerCap * cap : 0f;

        private static bool Prints(VisorMoonCardModel model, string landing, string number, string name, ref string got)
        {
            bool ok = model.Text(VisorMoonCardPiece.Landing) == landing && model.Text(VisorMoonCardPiece.Number) == number && model.Text(VisorMoonCardPiece.Name) == name
                && model.Printed(10f) == landing.Length;
            got += $" fresh:{ok}";
            return ok;
        }

        private static bool Conditions(string summary, string expected, ref string got)
        {
            var model = new VisorMoonCardModel();
            model.SetSummary(summary);
            bool ok = model.Text(VisorMoonCardPiece.ConditionsValue) == expected && model.Text(VisorMoonCardPiece.ConditionsLabel) == "CONDITIONS";
            got += $" '{model.Text(VisorMoonCardPiece.ConditionsValue)}'";
            return ok;
        }

        // The conditions' two rows for a text: as expected, neither's ink passing the text's right limit.
        private static bool Rows(string text, string first, string second, ref string got)
        {
            var model = new VisorMoonCardModel();
            model.SetAdvance(Advance);
            model.SetSummary("CONDITIONS: " + text);
            string one = model.Text(VisorMoonCardPiece.ConditionsValue);
            string two = model.Text(VisorMoonCardPiece.ConditionsValue2);
            bool within = ValueEnd(one.Length) + Overhang(one, 22f) <= VisorMoonCardModel.TextRight + 0.01f
                && ValueEnd(two.Length) + Overhang(two, 22f) <= VisorMoonCardModel.TextRight + 0.01f;
            got += $" '{one}'/'{two}'";
            return one == first && two == second && within;
        }

        // Where a conditions row of n glyphs ends: from x 668, cap 22, spacing 2.17.
        private static float ValueEnd(int glyphs) => 668f + glyphs * Advance * 22f + (glyphs - 1) * 2.17f;

        // The caret after a piece's last glyph with the budget spent exactly on it: the caret's x and y, false when none is drawn.
        private static bool CaretAfter(VisorMoonCardModel model, VisorMoonCardPiece piece, out float x, out float y)
        {
            int printed = 0;
            for (int i = 0; i <= (int)piece; i++)
                printed += model.Text((VisorMoonCardPiece)i).Length;
            float t = TimeFor(model, printed);
            x = y = 0f;
            return model.Printed(t) == printed && model.Caret(t, Advance, out x, out y, out _);
        }

        // The rows' places at x 484: each piece's baseline y and slope against the expected ones.
        private static bool Layout(VisorMoonCardModel model, string name, VisorMoonCardPiece[] rows, float[] y, float[] slope, ref string got)
        {
            bool ok = true;
            got += $" {name}:";
            for (int i = 0; i < rows.Length; i++)
            {
                float rowY = model.BaselineY(rows[i], 484f);
                float rowSlope = model.Slope(rows[i]);
                ok &= Near(rowY, y[i], 0.01f) && Near(rowSlope, slope[i], 5e-5f);
                got += $" {rowY:0.0}/{rowSlope:0.0000}";
            }

            return ok;
        }

        // The time at which the print has spent n of the characters before the security line.
        private static float TimeFor(VisorMoonCardModel model, int printed) =>
            VisorMoonCardModel.PrintStart + VisorMoonCardModel.PrintSeconds * printed / model.Printed(VisorMoonCardModel.SecurityPrintStart);

        // What is on the card at t: each piece's printed start, the pieces with a character shown joined by '/'.
        private static string Visible(VisorMoonCardModel model, float t)
        {
            int printed = model.Printed(t);
            var parts = new List<string>();
            for (int i = 0; i < VisorMoonCardModel.PieceCount; i++)
            {
                var piece = (VisorMoonCardPiece)i;
                int shown = model.Shown(piece, printed);
                if (shown > 0)
                    parts.Add(model.Text(piece).Substring(0, shown));
            }

            return string.Join("/", parts);
        }

        private static bool Near(float a, float b, float tolerance) => Math.Abs(a - b) <= tolerance;
    }
}
