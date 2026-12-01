using System;
using UnityEngine;
using Y4NGZUI.Themes.Immersive;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// The frame chat's engine-free rules: where the rows sit and lean, how a stock log entry splits, which rows show, the
    /// spine's height, the levels, the 0.18 s step and 0.15 s fade, the dim of a lit row after 4 s, the typed row's caret
    /// and underline and the cut of a long row (<see cref="VisorChatModel"/>). The
    /// expected numbers are the approved pictures' own.
    /// </summary>
    internal static class VisorChatRows
    {
        private const float TextLetter = 12f; // a text letter's advance at the text cap, frame px
        private const float NameLetter = 12.7f; // a name letter's advance at the name cap with its spacing, frame px

        private static readonly string[] Lines =
        {
            Say("Jess", "found the apparatus"), Say("Marco", "two turrets past the stairs"), Say("Iris", "heading back"),
            Say("Tomas", "door is locked"), Say("Ana", "bring the key"), Say("Ben", "on my way"),
        };

        private static readonly string[] Names = { "JESS", "MARCO", "IRIS", "TOMAS", "ANA", "BEN" };

        internal static void Run(Action<bool, string> assert)
        {
            RowsFanOutAlongTheLowerLine(assert);
            EntriesSplitIntoNameAndText(assert);
            SystemLinesHaveNoName(assert);
            RowsFollowTheLog(assert);
            FirstSightAndReplacementStandAtRest(assert);
            SpineHeightFollowsTheTopRow(assert);
            LevelsFollowTheState(assert);
            StepEasesTheRowsUp(assert);
            FadeBlendsTheLevels(assert);
            FifthMessagePushesTheOldestOut(assert);
            TypingKeepsFourRowsAboveTheTypedRow(assert);
            SendingALineArrivesFromWhatIsDrawn(assert);
            CaretAndUnderlineFollowTheTypedText(assert);
            LongRowsAreCut(assert);
            FreshRowDimsAfterFourSeconds(assert);
            LeaningUnderlineReshapesAlongItsLine(assert);
            SpineReshapeMovesTheTopEndAndKeepsTheBottom(assert);
            LiftRisesToTheCornerLimit(assert);
            LiftRaisesEveryPlacement(assert);
            LiftTargetAndTween(assert);
        }

        // The bottom row's baseline at the text start is 104.4 px above the frame's bottom (1440); each row above is about
        // 44.5 px higher there and the lines lean less the higher they are.
        private static void RowsFanOutAlongTheLowerLine(Action<bool, string> assert)
        {
            float[] expected = { 1335.6f, 1291.1f, 1246.6f, 1202.1f, 1157.7f };
            float[] slopes = { -0.1460f, -0.1355f, -0.1250f, -0.1144f };
            bool places = true;
            bool leans = true;
            string got = string.Empty;
            for (int row = 0; row < expected.Length; row++)
            {
                float y = VisorChatModel.BaselineY(row, -32.6f);
                places &= Near(y, expected[row], 0.3f);
                got += $" {y:0.0}";
            }

            for (int row = 0; row < slopes.Length; row++)
            {
                float slope = VisorChatModel.Slope(row);
                leans &= Near(slope, slopes[row], 0.0006f);
                got += $" {slope:0.0000}";
            }

            assert(places && leans && Near(1440f - VisorChatModel.BaselineY(0f, VisorChatModel.TextStart), 104.4f, 0.3f),
                $"VC-G1: the bottom row's baseline at x -32.6 is 1335.6 (104.4 above the frame's bottom), the rows above 1291.1, 1246.6, 1202.1 and 1157.7, and the slopes -0.1460, -0.1355, -0.1250 and -0.1144 fan out (got{got}).");
        }

        private static void EntriesSplitIntoNameAndText(Action<bool, string> assert)
        {
            VisorChatModel.Split("<color=#FF0000>Jess</color>: <color=#FFFF00>'found the apparatus'</color>", out string name, out string text);
            VisorChatModel.Split("<color=#3AA8FF>Jess</color>: <color=#FFFF00>'found the apparatus'</color>", out string otherName, out string otherText);
            VisorChatModel.Split("<color=#FF0000>Jess</color>: <color=#FFFF00>'it's here'</color>", out _, out string apostrophe);
            assert(name == "JESS" && text == "found the apparatus" && otherName == "JESS" && otherText == "found the apparatus" && apostrophe == "it's here",
                $"VC-S1: a player entry splits into its name in capitals and its text without the quotes, whatever the first colour is; an apostrophe inside the text stays (got '{name}' '{text}', '{otherName}' '{otherText}', '{apostrophe}').");
        }

        private static void SystemLinesHaveNoName(Action<bool, string> assert)
        {
            VisorChatModel.Split("<color=#7069ff>Marco joined the ship.</color>", out string name, out string text);
            VisorChatModel.Split("Marco joined the ship.", out string plainName, out string plainText);
            assert(name == null && text == "Marco joined the ship." && plainName == null && plainText == "Marco joined the ship.",
                $"VC-S2: a system line has no name and its text without tags; an untagged entry is a system line too (got '{name}' '{text}', '{plainName}' '{plainText}').");
        }

        private static void RowsFollowTheLog(Action<bool, string> assert)
        {
            bool counts = true;
            for (int n = 1; n <= 4; n++)
            {
                VisorChatModel model = Model();
                model.SetLog(Log(Lines, 0, n), 0f);
                counts &= model.Count == n && model.Shown(n - 1).RowsUp == 0f && model.Shown(0).RowsUp == n - 1
                    && Joined(model) == string.Join(",", Names, 0, n);
            }

            VisorChatModel pushed = Model();
            pushed.SetLog(Log(Lines, 0, 4), 0f);
            pushed.SetLog(Log(Lines, 1, 4), 0f);
            string whileLeaving = Joined(pushed) + "/" + pushed.Leaving?.Name;
            pushed.Step(1f);
            string afterwards = Joined(pushed) + "/" + pushed.Leaving?.Name;

            VisorChatModel six = Model();
            six.SetLog(Log(Lines, 0, 6), 0f);

            VisorChatModel empty = Model();
            empty.SetLog(string.Empty, 0f);

            VisorChatModel rewritten = Model();
            rewritten.SetLog(Log(Lines, 0, 3), 0f);
            int version = rewritten.Version;
            rewritten.SetLog(Log(Lines, 0, 3), 1f);
            bool unchanged = rewritten.Version == version && !rewritten.Moving;
            rewritten.SetLog(Log(Lines, 2, 3), 2f);
            bool atRest = !rewritten.Moving && rewritten.Fresh == null && Joined(rewritten) == "IRIS,TOMAS,ANA"
                && Near(rewritten.Shown(0).NameLevel, 0.36f, 1e-4f) && Near(rewritten.Shown(2).TextLevel, 0.30f, 1e-4f) && rewritten.Shown(2).RowsUp == 0f;

            // A line that repeats an earlier one is still an arrival; a fifth identical line leaves the rows as they are.
            string same = Say("Jess", "same");
            VisorChatModel repeated = Model();
            repeated.SetLog(Log(same, same), 0f);
            repeated.SetLog(Log(same, same, same), 0f);
            bool repeats = repeated.Count == 3 && repeated.Moving && repeated.Fresh == repeated.Shown(2);
            VisorChatModel full = Model();
            full.SetLog(Log(Lines[1], same, same, same), 0f);
            full.SetLog(Log(same, same, same, same), 0f);
            bool shifted = full.Moving && full.Leaving != null && full.Fresh == full.Shown(3);
            full.Step(1f);
            int seen = full.Version;
            full.SetLog(Log(same, same, same, same), 2f);
            bool unseen = shifted && full.Version == seen && !full.Moving && full.Leaving == null && full.Fresh == full.Shown(3);

            assert(counts && whileLeaving == "MARCO,IRIS,TOMAS,ANA/JESS" && afterwards == "MARCO,IRIS,TOMAS,ANA/" && Joined(six) == "IRIS,TOMAS,ANA,BEN"
                    && empty.Count == 0 && !empty.SpineShown && unchanged && atRest && repeats && unseen,
                $"VC-L1: 1 to 4 entries give that many rows, newest on the bottom slot; a fifth keeps 4 after its step and drops the oldest; 6 entries show the last 4; an empty log shows none and no spine; an unchanged log does nothing and a rewritten one stands at rest; a line that repeats an earlier one (a, a to a, a, a) is an arrival and a fifth identical line is not seen (got counts {counts}, {whileLeaving} then {afterwards}, six {Joined(six)}, empty {empty.Count}, unchanged {unchanged}, rewritten {atRest}, repeats {repeats}, unseen {unseen}).");
        }

        // The first log with lines, a new log after a cleared one and lines replaced by others (not an append or a shift
        // by one) stand at rest: no step, no fade, no fresh row, no marker.
        private static void FirstSightAndReplacementStandAtRest(Action<bool, string> assert)
        {
            VisorChatModel first = Model();
            first.SetLog(Log(Lines, 0, 2), 0f);
            bool firstSight = AtRest(first, 2);

            VisorChatModel cleared = Model();
            cleared.SetLog(Log(Lines, 0, 3), 0f);
            cleared.SetLog(string.Empty, 1f);
            bool none = cleared.Count == 0 && !cleared.SpineShown && !cleared.Moving;
            cleared.SetLog(Log(Lines, 3, 1), 2f);
            bool afterClear = none && cleared.Count == 1 && cleared.Moving && cleared.Fresh == cleared.Shown(0) && Places(cleared, -1f) && Rows(cleared, 0, 1, 0f, 0f, 0f)
                && !cleared.SpineShown && Joined(cleared) == "TOMAS";
            cleared.Step(3f);
            afterClear &= Places(cleared, 0f) && Rows(cleared, 0, 1, 1f, 0.95f, 1f) && Near(cleared.SpineLevel, 0.50f, 1e-3f);

            VisorChatModel empty = Model();
            empty.SetLog(string.Empty, 0f);
            bool seenEmpty = empty.Count == 0 && !empty.Moving;
            empty.SetLog(Log(Lines, 0, 1), 1f);
            bool enters = seenEmpty && empty.Count == 1 && empty.Moving && empty.Fresh == empty.Shown(0) && Places(empty, -1f);
            empty.Step(2f);
            enters &= Places(empty, 0f) && Rows(empty, 0, 1, 1f, 0.95f, 1f) && !empty.Moving;

            VisorChatModel replaced = Model();
            replaced.SetLog(Log(Lines, 0, 4), 0f);
            replaced.SetLog(Log(Lines, 2, 4), 1f);
            bool others = AtRest(replaced, 4) && Joined(replaced) == "IRIS,TOMAS,ANA,BEN";

            VisorChatModel lit = Model();
            lit.SetLog(Log(Lines, 0, 2), 0f);
            lit.SetLog(Log(Lines, 0, 3), 0f);
            bool arrived = lit.Moving && lit.Fresh != null;
            lit.SetLog(Log(Lines, 3, 3), 1f);
            bool dimmed = arrived && AtRest(lit, 3) && Joined(lit) == "TOMAS,ANA,BEN";

            assert(firstSight && afterClear && enters && others && dimmed,
                $"VC-L3: the first log the model is given and a log whose lines are replaced by others show at rest, with no step, no fade, no fresh row and no marker; a line after a cleared or an empty log is an arrival, rising from one row below the bottom slot, lit 1.0 / 0.95 with its marker (got first {firstSight}, after clear {afterClear}, after an empty log {enters}, replaced {others}, replacing a lit row {dimmed}).");
        }

        private static void SpineHeightFollowsTheTopRow(Action<bool, string> assert)
        {
            VisorChatModel one = Settled(1, false);
            VisorChatModel three = Settled(3, false);
            VisorChatModel four = Settled(4, false);
            VisorChatModel typed = Settled(4, true);
            bool heights = Near(one.SpineHookY, 1314.5f, 0.3f) && Near(three.SpineHookY, 1225.3f, 0.3f) && Near(four.SpineHookY, 1180.7f, 0.3f)
                && Near(typed.SpineHookY, 1136.0f, 0.3f);
            bool deltas = Near(typed.SpineDelta, 0f, 0.01f) && Near(four.SpineDelta, 44.63f, 0.01f) && Near(three.SpineDelta, 89.26f, 0.01f)
                && Near(one.SpineDelta, 178.52f, 0.01f);
            bool bottom = Near(VisorChatModel.SpineBottomY, 1347.65f, 0.3f);
            assert(heights && deltas && bottom && one.SpineShown && typed.SpineShown,
                $"VC-L2: the spine's hook is at 1225.3 for three rows, 1180.7 for four, 1136.0 for four above a typed row (no stretch) and 1314.5 for one; the stretch is a whole number of 44.63 px pitches and the bottom stays at 1347.65 (got hooks {one.SpineHookY:0.0}/{three.SpineHookY:0.0}/{four.SpineHookY:0.0}/{typed.SpineHookY:0.0}, deltas {one.SpineDelta:0.00}/{three.SpineDelta:0.00}/{four.SpineDelta:0.00}/{typed.SpineDelta:0.00}).");
        }

        private static void LevelsFollowTheState(Action<bool, string> assert)
        {
            VisorChatModel rest = Model();
            rest.SetLog(Log(Lines, 0, 3), 0f);
            bool atRest = rest.Fresh == null && Rows(rest, 0, 3, 0.36f, 0.30f, 0f) && Near(rest.SpineLevel, 0.30f, 1e-3f) && rest.UnderlineLevel == 0f;

            VisorChatModel lit = Model();
            lit.SetLog(Log(Lines, 0, 3), 0f);
            lit.SetLog(Log(Lines, 0, 4), 0f);
            lit.Step(1f);
            bool fresh = lit.Fresh == lit.Shown(3) && Rows(lit, 0, 3, 0.40f, 0.34f, 0f) && Rows(lit, 3, 1, 1f, 0.95f, 1f) && Near(lit.SpineLevel, 0.50f, 1e-3f);

            lit.SetTyping(true, 2f);
            lit.Step(3f);
            bool typing = Rows(lit, 0, 3, 0.55f, 0.50f, 0f) && Rows(lit, 3, 1, 1f, 0.95f, 1f) && Near(lit.SpineLevel, 0.50f, 1e-3f)
                && Near(lit.UnderlineLevel, 0.60f, 1e-3f) && Near(lit.TypedLevel, 1f, 1e-3f);

            VisorChatModel second = Model();
            second.SetLog(Log(Lines, 0, 3), 0f);
            second.SetLog(Log(Lines, 0, 4), 0f);
            second.Step(1f);
            second.SetLog(Log(Lines, 1, 4), 2f);
            second.Step(3f);
            bool older = second.Fresh == second.Shown(3) && Rows(second, 0, 3, 0.40f, 0.34f, 0f) && Rows(second, 3, 1, 1f, 0.95f, 1f);

            VisorChatModel hush = Model();
            hush.SetLog(Log(Lines, 0, 3), 0f);
            hush.SetTyping(true, 0f);
            hush.Step(1f);
            bool typingAtRest = Rows(hush, 0, 3, 0.55f, 0.50f, 0f) && Near(hush.SpineLevel, 0.50f, 1e-3f);
            hush.SetTyping(false, 2f);
            hush.Step(3f);
            bool back = Rows(hush, 0, 3, 0.36f, 0.30f, 0f) && Near(hush.SpineLevel, 0.30f, 1e-3f) && hush.UnderlineLevel == 0f && hush.TypedLevel == 0f;

            assert(atRest && fresh && typing && older && typingAtRest && back,
                $"VC-V1: at rest 0.36 / 0.30, spine 0.30, no marker; after an arrival the new row is 1.0 / 0.95 with its marker, the older ones 0.40 / 0.34 and the spine 0.50; typing makes the log rows 0.55 / 0.50 (a fresh row keeps its levels) with the underline 0.60 and the typed text and caret 1.0; a second arrival makes the first fresh row an older one (got rest {atRest}, fresh {fresh}, typing {typing}, second {older}, typing alone {typingAtRest}, back {back}).");
        }

        private static void StepEasesTheRowsUp(Action<bool, string> assert)
        {
            VisorChatModel model = Model();
            model.SetLog(Log(Lines, 0, 3), 0f);
            int[] slots = { model.Shown(0).Slot, model.Shown(1).Slot, model.Shown(2).Slot };
            int revision = model.Shown(0).Revision;
            model.SetLog(Log(Lines, 0, 4), 0f);
            bool bound = model.Shown(0).Slot == slots[0] && model.Shown(1).Slot == slots[1] && model.Shown(2).Slot == slots[2]
                && Array.IndexOf(slots, model.Shown(3).Slot) < 0 && model.Shown(0).Revision == revision;
            bool start = model.Moving && Places(model, 2f, 1f, 0f, -1f);
            var slopes = new float[4];
            bool leansToTheDestination = true;
            for (int i = 0; i < 4; i++)
            {
                slopes[i] = model.Shown(i).Slope;
                leansToTheDestination &= slopes[i] == VisorChatModel.Slope(3 - i);
            }

            float baselineStart = VisorChatModel.BaselineY(model.Shown(1).RowsUp, 0f);
            model.Step(0.09f);
            bool half = Places(model, 2.875f, 1.875f, 0.875f, -0.125f);
            bool slopesHold = true;
            for (int i = 0; i < 4; i++)
                slopesHold &= model.Shown(i).Slope == slopes[i];
            bool baselineMoves = Math.Abs(VisorChatModel.BaselineY(model.Shown(1).RowsUp, 0f) - baselineStart) > 1f;
            model.Step(0.18f);
            bool end = !model.Moving && Places(model, 3f, 2f, 1f, 0f);
            for (int i = 0; i < 4; i++)
                slopesHold &= model.Shown(i).Slope == slopes[i];
            bool still = !model.Step(0.5f) && Places(model, 3f, 2f, 1f, 0f);
            assert(start && half && end && still && bound && leansToTheDestination && slopesHold && baselineMoves,
                $"VC-T1: at the arrival instant every row is one row lower than its place (the new row one below the bottom slot), at 0.09 s 0.875 of the way, at 0.18 s in place and nothing moves after; each row keeps its label pair (slot), and its slope is its destination slot's from the first frame to the last while its baseline moves (got start {start}, half {half}, end {end}, still {still}, slots {bound}, destination slopes {leansToTheDestination}, slopes hold {slopesHold}, baseline moves {baselineMoves}).");
        }

        private static void FadeBlendsTheLevels(Action<bool, string> assert)
        {
            VisorChatModel model = Model();
            model.SetLog(Log(Lines, 0, 3), 0f);
            model.SetLog(Log(Lines, 0, 4), 0f);
            model.Step(0.075f);
            bool half = Rows(model, 3, 1, 0.50f, 0.475f, 0.5f) && Rows(model, 0, 3, 0.38f, 0.32f, 0f) && Near(model.SpineLevel, 0.40f, 1e-3f);
            model.Step(0.15f);
            bool full = Rows(model, 3, 1, 1f, 0.95f, 1f) && Rows(model, 0, 3, 0.40f, 0.34f, 0f) && Near(model.SpineLevel, 0.50f, 1e-3f) && model.Moving;
            assert(half && full,
                $"VC-T2: at 0.075 s the new row is at half its levels (0.50 / 0.475), the marker at 0.5, the spine at 0.40 and the older rows at 0.38 / 0.32; at 0.15 s all are at their end values while the step still runs (got half {half}, full {full}).");
        }

        private static void FifthMessagePushesTheOldestOut(Action<bool, string> assert)
        {
            VisorChatModel model = Model();
            model.SetLog(Log(Lines, 0, 4), 0f);
            model.SetLog(Log(Lines, 1, 4), 0f);
            VisorChatRow leaving = model.Leaving;
            bool begins = leaving != null && leaving.Name == "JESS" && Near(leaving.RowsUp, 3f, 1e-4f) && Near(leaving.NameLevel, 0.36f, 1e-3f);
            bool bound = model.Shown(0).Name == "MARCO" && model.Shown(0).Slot != leaving.Slot && leaving.Slope == VisorChatModel.Slope(4);
            model.Step(0.075f);
            bool fading = Near(leaving.NameLevel, 0.18f, 1e-3f) && Near(leaving.TextLevel, 0.15f, 1e-3f);
            model.Step(0.15f);
            bool faded = model.Leaving == leaving && leaving.NameLevel == 0f && leaving.TextLevel == 0f && Near(leaving.RowsUp, 4f, 0.01f);
            model.Step(0.18f);
            bool gone = model.Leaving == null && !leaving.Active && model.Count == 4 && !model.Moving;
            assert(begins && bound && fading && faded && gone,
                $"VC-T3: a fifth message's leaving row rises one row above the top slot and is at level 0 when the fade ends, then it is gone (got begins {begins}, bound {bound}, fading {fading}, faded {faded}, gone {gone}).");
        }

        // With four log rows above the typed row a new line pushes the oldest out: the log never shows more than four rows
        // (rows up 1 to 4), the spine's top stays on 4 and the leaving row fades above them. Typing that opens during an
        // arrival's step moves on from what is drawn.
        private static void TypingKeepsFourRowsAboveTheTypedRow(Action<bool, string> assert)
        {
            VisorChatModel model = Settled(4, true);
            bool before = Places(model, 4f, 3f, 2f, 1f) && Near(model.SpineTop, 4f, 1e-4f);
            model.SetLog(Log(Lines, 1, 4), 2f);
            VisorChatRow leaving = model.Leaving;
            bool begins = leaving != null && leaving.Name == "JESS" && Near(leaving.RowsUp, 4f, 1e-4f) && Near(leaving.NameLevel, 0.55f, 1e-3f);
            model.Step(2.075f);
            bool middle = Near(model.SpineTop, 4f, 1e-4f) && Near(model.SpineDelta, 0f, 1e-3f) && Near(leaving.NameLevel, 0.275f, 1e-3f);
            for (int i = 0; i < model.Count; i++)
                middle &= model.Shown(i).RowsUp <= 4f + 1e-4f;
            model.Step(2.15f);
            bool faded = leaving.NameLevel == 0f && Near(leaving.RowsUp, 5f, 0.01f);
            model.Step(2.2f);
            bool end = model.Leaving == null && !model.Moving && Places(model, 4f, 3f, 2f, 1f) && Near(model.SpineTop, 4f, 1e-4f) && Near(model.SpineDelta, 0f, 1e-3f)
                && Joined(model) == "MARCO,IRIS,TOMAS,ANA" && Rows(model, 0, 3, 0.55f, 0.50f, 0f) && Rows(model, 3, 1, 1f, 0.95f, 1f);

            // Typing that opens in the frame an arrival began, and halfway through its step, moves on from what is drawn.
            VisorChatModel opening = Model();
            opening.SetLog(Log(Lines, 0, 3), 0f);
            opening.SetLog(Log(Lines, 0, 4), 0f);
            opening.SetTyping(true, 0f);
            bool continuous = opening.Moving && Places(opening, 2f, 1f, 0f, -1f) && Rows(opening, 3, 1, 0f, 0f, 0f) && Rows(opening, 0, 3, 0.36f, 0.30f, 0f);
            opening.Step(0.18f);
            bool settled = Places(opening, 4f, 3f, 2f, 1f) && Rows(opening, 3, 1, 1f, 0.95f, 1f) && Rows(opening, 0, 3, 0.55f, 0.50f, 0f);
            opening.Step(1f);
            bool typed = !opening.Moving && Places(opening, 4f, 3f, 2f, 1f) && Near(opening.SpineTop, 4f, 1e-4f) && Near(opening.SpineDelta, 0f, 1e-3f);

            VisorChatModel midway = Model();
            midway.SetLog(Log(Lines, 0, 3), 0f);
            midway.SetLog(Log(Lines, 0, 4), 0f);
            midway.Step(0.09f);
            midway.SetTyping(true, 0.09f);
            bool resumes = Places(midway, 2.875f, 1.875f, 0.875f, -0.125f);
            midway.Step(0.18f);
            bool eases = Places(midway, 3.859375f, 2.859375f, 1.859375f, 0.859375f);

            assert(before && begins && middle && faded && end && continuous && settled && typed && resumes && eases,
                $"VC-T4: with four log rows above the typed row a new line keeps the log on rows 1 to 4 and the spine's top on 4 (no stretch) while the leaving row fades above them; typing that opens in an arrival's first frame leaves every row and level where it is drawn and then moves them one row up, and typing that opens halfway through (rows 2.875, 1.875, 0.875, -0.125) eases from there (got before {before}, begins {begins}, middle {middle}, faded {faded}, end {end}, continuous {continuous}, settled {settled}, typed {typed}, resumes {resumes}, eases {eases}).");
        }

        // The frame the player sends a line: the stock game adds it to the log and ends the typing in one call, so the model
        // gets the typing's end and the line in the same frame. What is drawn stays where it was: the log rows keep their rows,
        // the typed row goes at once, the new line rises into the bottom row fading in, and a full list's oldest row fades out.
        private static void SendingALineArrivesFromWhatIsDrawn(Action<bool, string> assert)
        {
            string got = string.Empty;
            bool all = true;
            foreach (int rows in new[] { 2, 4 })
            {
                VisorChatModel model = Typing(rows);
                int old = rows;
                var before = new float[rows];
                for (int i = 0; i < rows; i++)
                    before[i] = model.Shown(i).RowsUp;
                int from = rows == 4 ? 1 : 0;
                int count = rows == 4 ? 4 : 3;
                model.SetTyping(false, 0f);
                model.SetLog(Log(Lines, from, count), 0f);
                VisorChatRow leaving = model.Leaving;

                // The frame it arrives: no row differs from the frame before.
                int kept = rows == 4 ? 3 : 2;
                bool still = !model.Typing && model.Moving && model.Count == count && (rows == 4 ? leaving != null && leaving.Name == "JESS" && Near(leaving.RowsUp, before[0], 1e-4f) : leaving == null);
                for (int i = 0; i < kept; i++)
                    still &= Near(model.Shown(i).RowsUp, before[i + (rows == 4 ? 1 : 0)], 1e-4f) && Near(model.Shown(i).NameLevel, 0.55f, 1e-3f) && Near(model.Shown(i).TextLevel, 0.50f, 1e-3f);
                VisorChatRow sent = model.Shown(count - 1);
                still &= sent.Name == (rows == 4 ? "ANA" : "IRIS") && Near(sent.RowsUp, -1f, 1e-4f) && Rows(model, count - 1, 1, 0f, 0f, 0f) && Near(model.SpineLevel, 0.50f, 1e-3f)
                    && Near(model.SpineTop, rows, 1e-4f) && model.Fresh == sent && model.TypedLevel == 0f && model.UnderlineLevel == 0f;

                // Half way (0.09 s): the rows keep their places, the new line is 0.875 up and 0.6 of the way lit, the leaving row 0.6 of the way out.
                model.Step(0.09f);
                bool middle = Near(sent.RowsUp, -0.125f, 1e-3f) && Near(sent.NameLevel, 0.60f, 1e-3f) && Near(sent.TextLevel, 0.57f, 1e-3f) && Near(sent.MarkerLevel, 0.60f, 1e-3f)
                    && Near(model.Shown(0).NameLevel, 0.46f, 1e-3f) && Near(model.SpineTop, rows - 0.875f + (rows == 4 ? 0f : 0.875f), 1e-3f);
                for (int i = 0; i < kept; i++)
                    middle &= Near(model.Shown(i).RowsUp, before[i + (rows == 4 ? 1 : 0)], 1e-4f);
                if (rows == 4)
                    middle &= leaving.Active && Near(leaving.RowsUp, 4.875f, 1e-3f) && Near(leaving.NameLevel, 0.22f, 1e-3f) && Near(leaving.TextLevel, 0.20f, 1e-3f);

                model.Step(0.18f);
                bool end = !model.Moving && model.Leaving == null && (leaving == null || !leaving.Active) && Places(model, rows == 4 ? new[] { 3f, 2f, 1f, 0f } : new[] { 2f, 1f, 0f })
                    && Rows(model, 0, count - 1, 0.40f, 0.34f, 0f) && Rows(model, count - 1, 1, 1f, 0.95f, 1f) && Near(model.SpineLevel, 0.50f, 1e-3f)
                    && Near(model.SpineTop, count - 1, 1e-4f);
                all &= still && middle && end;
                got += $" [{old}: still {still}, middle {middle}, end {end}]";
            }

            assert(all,
                $"VC-T6: the frame a line is sent (typing ends and the line arrives together), with 2 and with 4 log rows above the typed row: every row stays at its drawn place and level (rows 4, 3, 2, 1 stay 3, 2, 1 and the oldest of four, level 0.55, fades out to 0 while rising to 5), the typed row is gone, the new line is 1 row below the bottom slot at level 0, then at 0.09 s 0.875 up and at 0.6 of its levels (0.60 / 0.57, marker 0.60), at 0.18 s in the bottom slot lit 1.0 / 0.95 with its marker and the rows above 0.40 / 0.34 (got{got}).");

            // The line first and the typing's end after it reach the same end state with no row jumping either.
            VisorChatModel reverse = Typing(4);
            reverse.SetLog(Log(Lines, 1, 4), 0f);
            reverse.SetTyping(false, 0f);
            bool noJump = reverse.Leaving != null && Near(reverse.Leaving.RowsUp, 4f, 1e-4f) && Near(reverse.Shown(0).RowsUp, 3f, 1e-4f) && Near(reverse.Shown(1).RowsUp, 2f, 1e-4f)
                && Near(reverse.Shown(2).RowsUp, 1f, 1e-4f) && Near(reverse.Shown(0).NameLevel, 0.55f, 1e-3f) && Rows(reverse, 3, 1, 0f, 0f, 0f);
            reverse.Step(0.18f);
            bool same = reverse.Leaving == null && Places(reverse, 3f, 2f, 1f, 0f) && Rows(reverse, 0, 3, 0.40f, 0.34f, 0f) && Rows(reverse, 3, 1, 1f, 0.95f, 1f)
                && Near(reverse.SpineTop, 3f, 1e-4f) && Near(reverse.SpineLevel, 0.50f, 1e-3f);
            assert(noJump && same,
                $"VC-T7: the line before the typing's end in the same frame draws what was on screen (rows 3, 2, 1, the oldest still at 4 with level 0.55) and ends where the other order does: rows 3, 2, 1, 0, lit new line, spine top 3 (got no jump {noJump}, same end {same}).");
        }

        private static void CaretAndUnderlineFollowTheTypedText(Action<bool, string> assert)
        {
            VisorChatModel model = Model(letter: 11.79f); // 'on my way' is 106.1 px wide
            model.SetLog(Log(Lines, 0, 3), 0f);
            model.SetTyping(true, 0f);
            model.Step(1f);
            model.SetTyped("on my way", 9);
            bool typed = Near(model.CaretX, 77.7f, 0.2f) && Near(model.UnderlineEnd, 146.3f, 0.2f) && Near(model.UnderlineDelta, 146.3f - 156.55f, 0.2f)
                && Near(model.CaretY, 1319.5f, 0.3f) && model.TypedShown == "on my way";
            bool higher = Places(model, 3f, 2f, 1f);
            model.SetTyped("on my way", 2);
            bool inside = Near(model.CaretX, -4.8f, 0.2f) && Near(model.UnderlineEnd, 146.3f, 0.2f);
            model.SetTyped(string.Empty, 0);
            bool empty = Near(model.CaretX, -28.4f, 0.2f) && Near(model.UnderlineEnd, 40.2f, 0.2f) && Near(model.UnderlineDelta, 40.2f - 156.55f, 0.2f);
            assert(typed && higher && inside && empty,
                $"VC-C1: a typed width of 106.1 puts the caret at 77.7 and the underline's end at 146.3 (156.55 less 10.25); an empty field -28.4 and 40.2; the caret sits on the bottom slot's baseline and the log rows one row higher (got {model.CaretX:0.0}, {model.UnderlineEnd:0.0}, typed {typed}, higher {higher}, inside {inside}, empty {empty}).");
        }

        private static void LongRowsAreCut(Action<bool, string> assert)
        {
            // 12 name letters and 49 text letters fit whole: 152.4 + 14.6 + 588 is 755, within 760.
            VisorChatModel whole = Model();
            whole.SetLog(Log(Say("Abcdefghijkl", new string('a', 49))), 0f);
            VisorChatRow wholeRow = whole.Shown(0);
            whole.Shape(wholeRow, NameWidth(wholeRow));
            bool fits = wholeRow.ShownName == "ABCDEFGHIJKL" && wholeRow.Shown == new string('a', 49) && Near(wholeRow.TextX, 134.4f, 0.1f);

            VisorChatModel cutName = Model();
            cutName.SetLog(Log(Say(new string('x', 20), "hi")), 0f);
            bool name = cutName.Shown(0).ShownName == new string('X', 11) + "\u2026";

            // 760 less the 4-letter name's 50.8 and the 14.6 gap leaves 694.6: 56 letters and the ellipsis are 57 glyphs.
            VisorChatModel cut = Model("~");
            cut.SetLog(Log(Say("Jess", new string('a', 90))), 0f);
            VisorChatRow cutRow = cut.Shown(0);
            cut.Shape(cutRow, NameWidth(cutRow));
            bool ends = cutRow.Shown == new string('a', 56) + "~" && NameWidth(cutRow) + VisorChatModel.NameGap + cutRow.Shown.Length * TextLetter <= VisorChatModel.RowLimit;

            VisorChatModel system = Model();
            system.SetLog(Log("<color=#7069ff>Marco joined the ship.</color>"), 0f);
            VisorChatRow systemRow = system.Shown(0);
            system.Shape(systemRow, 0f);
            bool plain = systemRow.ShownName == null && Near(systemRow.TextX, -32.6f, 1e-3f) && systemRow.Shown == "Marco joined the ship.";

            cut.SetTyped(new string('b', 100), 100);
            bool typed = cut.TypedShown == new string('b', 62) + "~";

            assert(fits && name && ends && plain && typed,
                $"VC-X1: a 49-letter text after a 12-letter name is whole; a 20-letter name keeps 11 letters and the ellipsis; a 90-letter text is cut with the ellipsis passed in to end within 760; a system line starts at the text start; the typed text is cut the same way (got fits {fits}, name {name}, ends {ends} '{cutRow.Shown.Length}', plain {plain}, typed {typed}).");
        }

        // A new row stays lit for 4 s after its arrival, then over 0.5 s (ease-out cubic) every level returns to the old-line
        // look; a new arrival restarts the clock; while typing the unlit look is the typing levels.
        private static void FreshRowDimsAfterFourSeconds(Action<bool, string> assert)
        {
            VisorChatModel model = Model();
            model.SetLog(Log(Lines, 0, 3), 0f);
            model.SetLog(Log(Lines, 0, 4), 0f);
            model.Step(3.9f);
            bool lit = model.Fresh == model.Shown(3) && Rows(model, 3, 1, 1f, 0.95f, 1f) && Rows(model, 0, 3, 0.40f, 0.34f, 0f)
                && Near(model.SpineLevel, 0.50f, 1e-3f) && !model.Moving;
            bool began = model.Step(4.25f);
            VisorChatRow row = model.Shown(3);
            bool dimming = began && model.Moving && Near(row.NameLevel, 0.44f, 0.005f) && Near(row.TextLevel, 0.38125f, 0.005f) && Near(row.MarkerLevel, 0.125f, 0.005f)
                && Rows(model, 0, 3, 0.365f, 0.305f, 0f) && Near(model.SpineLevel, 0.325f, 0.005f);
            bool changed = model.Step(4.5f);
            bool rest = changed && AtRest(model, 4) && !model.Step(5f);

            VisorChatModel again = Model();
            again.SetLog(Log(Lines, 0, 3), 0f);
            again.SetLog(Log(Lines, 0, 4), 0f);
            again.SetLog(Log(Lines, 1, 4), 2f);
            again.Step(5.9f);
            bool restarted = again.Fresh == again.Shown(3) && Rows(again, 3, 1, 1f, 0.95f, 1f) && Rows(again, 0, 3, 0.40f, 0.34f, 0f)
                && Near(again.SpineLevel, 0.50f, 1e-3f);
            again.Step(6.5f);
            bool restedLater = AtRest(again, 4);

            VisorChatModel typing = Model();
            typing.SetLog(Log(Lines, 0, 3), 0f);
            typing.SetLog(Log(Lines, 0, 4), 0f);
            typing.SetTyping(true, 1f);
            typing.Step(5f);
            bool typed = !typing.Moving && typing.Fresh == null && Places(typing, 4f, 3f, 2f, 1f) && Rows(typing, 0, 4, 0.55f, 0.50f, 0f)
                && Near(typing.SpineLevel, 0.50f, 1e-3f);

            assert(lit && dimming && rest && restarted && restedLater && typed,
                $"VC-T5: a new row is still 1.0 / 0.95 with its marker and the spine 0.50 at 3.9 s; at 4.25 s the row's name is 0.44 on its way to 0.36 / 0.30, the marker 0.125, the older rows 0.365 / 0.305 and the spine 0.325; from 4.5 s the rest look and nothing moves; a second line at 2 s restarts the clock (lit at 5.9 s, at rest at 6.5 s); while typing the rows end at 0.55 / 0.50 and the spine at 0.50 (got lit {lit}, dimming {dimming} {row.NameLevel:0.000}, rest {rest}, restarted {restarted}, rested later {restedLater}, typing {typed}).");
        }

        // The typing line: a stroke leaning at the typing line's slope from x -46.7 to 156.55 with a tick past the cut, its lean
        // taken out of the mesh and put back by the group's shear. The vertices and what a reshape does to them, frame px.
        private static void LeaningUnderlineReshapesAlongItsLine(Action<bool, string> assert)
        {
            const float lean = -0.14839f;
            float[] xs = { -46.7f, -20f, 50f, 100f, 150f, 156.55f };
            float[] across = { 0f, 3f };
            var authored = new float[xs.Length * 2];
            var positions = new Vector3[authored.Length];
            for (int v = 0; v < authored.Length; v++)
            {
                authored[v] = 1341f + lean * xs[v / 2] + across[v % 2];
                positions[v] = new Vector3(xs[v / 2], -authored[v], 0f);
            }

            VisorChatModel.Unlean(positions, VisorChatModel.UnderlineLean);
            var triangles = new int[(xs.Length - 1) * 6];
            for (int j = 0; j < xs.Length - 1; j++)
                Array.Copy(new[] { 2 * j, 2 * j + 1, 2 * j + 2, 2 * j + 1, 2 * j + 3, 2 * j + 2 }, 0, triangles, j * 6, 6);

            var group = new VisorMeshGroup(Ink(positions, triangles));
            group.Place(0f, 0f, VisorChatModel.UnderlineLean);
            var at = new int[authored.Length];
            bool rest = Near(VisorChatModel.UnderlineLean, lean, 0.0001f);
            for (int v = 0; v < at.Length; v++)
            {
                at[v] = Find(group.Light, xs[v / 2], authored[v]);
                rest &= at[v] >= 0;
            }

            // The shift of each column of vertices: 0 up to the hold at -46.7, its share of d between, d from the cut at 140.33 on.
            float[] shrunk = { 0f, -16.62f, -60.18f, -91.30f, -116.4f, -116.4f };
            float[] grown = { 0f, 42.83f, 155.11f, 235.31f, 300f, 300f };
            bool shrinks = group.Reshape(0, 0f, -116.4f, VisorMeshAxis.X, VisorChatModel.UnderlineCut, VisorChatModel.UnderlineHold);
            bool shrunkAt = Moved(group, at, xs, authored, shrunk, lean);
            bool grows = group.Reshape(0, 0f, 300f, VisorMeshAxis.X, VisorChatModel.UnderlineCut, VisorChatModel.UnderlineHold);
            bool grownAt = Moved(group, at, xs, authored, grown, lean);
            assert(rest && shrinks && shrunkAt && grows && grownAt,
                $"VC-U1: the typing line's stroke, its lean taken out of the mesh and put back by the group's shear, sits at its authored place; reshaped along x by -116.4 or 300 (cut 140.33, hold -46.70) the ink up to the hold stays, the tick past the cut moves (d, 0.14839 x -d up) and the middle moves its share along the same line, each vertex keeping its distance from the line (got rest {rest}, shrunk {shrunkAt}, grown {grownAt}).");
        }

        // The spine: a vertical stroke with a hook at its top (top 1136.0, hook foot 1150.43) and its bottom end at 1347.65.
        private static void SpineReshapeMovesTheTopEndAndKeepsTheBottom(Action<bool, string> assert)
        {
            float[] ys = { 1136f, 1150.43f, 1347.65f };
            var positions = new[]
            {
                new Vector3(-46.2f, -ys[0], 0f), new Vector3(-44.2f, -ys[0], 0f), new Vector3(-46.2f, -ys[1], 0f), new Vector3(-44.2f, -ys[1], 0f),
                new Vector3(-46.2f, -ys[2], 0f), new Vector3(-44.2f, -ys[2], 0f), new Vector3(-38.2f, -ys[0], 0f), new Vector3(-38.2f, -ys[1], 0f),
            };
            var group = new VisorMeshGroup(Ink(positions, new[] { 0, 1, 2, 1, 3, 2, 2, 3, 4, 3, 5, 4, 1, 6, 3, 6, 7, 3 }));
            float[] frameX = { -46.2f, -44.2f, -46.2f, -44.2f, -46.2f, -44.2f, -38.2f, -38.2f };
            float[] frameY = { ys[0], ys[0], ys[1], ys[1], ys[2], ys[2], ys[0], ys[1] };
            var at = new int[positions.Length];
            bool rest = true;
            for (int v = 0; v < at.Length; v++)
            {
                at[v] = Find(group.Light, frameX[v], frameY[v]);
                rest &= at[v] >= 0;
            }

            // Two row pitches: the hook and the top end move 89.26 down, the bottom end stays.
            bool two = group.Reshape(0, 0f, 89.26f, VisorMeshAxis.Y, VisorChatModel.SpineCut, VisorChatModel.SpineHold);
            bool twoAt = true;
            for (int v = 0; v < at.Length; v++)
                twoAt &= At(group.Light, at[v], frameX[v], frameY[v] + (v < 4 || v > 5 ? 89.26f : 0f));

            // One row shown: 178.52 down, and the hook's lowest vertex (1328.95) is still above the held bottom end.
            bool one = group.Reshape(0, 0f, 178.52f, VisorMeshAxis.Y, VisorChatModel.SpineCut, VisorChatModel.SpineHold);
            bool oneAt = true;
            float lowest = float.MinValue;
            float held = float.MaxValue;
            VisorGlassPoseModel.FramePoint(0f, 0f, out _, out float originY);
            for (int v = 0; v < at.Length; v++)
            {
                bool moves = v < 4 || v > 5;
                oneAt &= At(group.Light, at[v], frameX[v], frameY[v] + (moves ? 178.52f : 0f));
                float frame = originY - group.Light.Y[at[v]];
                if (moves)
                    lowest = Math.Max(lowest, frame);
                else
                    held = Math.Min(held, frame);
            }

            assert(rest && two && twoAt && one && oneAt && lowest < held && Near(lowest, 1328.95f, 0.01f),
                $"VC-U2: a spine stroke reshaped along y (cut 1248.76, hold 1347.09) by 89.26 moves its hook and top end 89.26 down and keeps its bottom end; by 178.52 (one row shown) the hook's lowest vertex sits at 1328.95, above the held bottom end at 1347.65 (got rest {rest}, two {twoAt}, one {oneAt}, lowest {lowest:0.00}, held {held:0.00}).");
        }

        // The chat's lift over the visor radar's corner: the radar holds a limit frame y (953.49), the chat rises the rows
        // that bring its lowest ink (the spine's foot, 1347.65 at home) to it.
        private static void LiftRisesToTheCornerLimit(Action<bool, string> assert)
        {
            float rows = VisorChatModel.LiftRows(953.49f);
            VisorChatModel lifted = Model();
            lifted.SetLift(rows);
            VisorChatCorner.Hold(953.49f);
            float held = VisorChatModel.LiftRows(VisorChatCorner.Limit);
            VisorChatCorner.Release();
            float released = VisorChatModel.LiftRows(VisorChatCorner.Limit);
            assert(Near(rows, 8.83f, 0.01f) && Near(lifted.SpineFootY, 953.49f, 0.05f) && held == rows && released == 0f && float.IsNaN(VisorChatCorner.Limit),
                $"VC-LIFT1: a corner limit of 953.49 lifts the chat 8.83 rows and its spine's foot ends at 953.49; a corner held by the radar gives that lift and a released one none (got {rows:0.000} rows, foot {lifted.SpineFootY:0.00}, held {held:0.000}, released {released:0.000}).");

            bool home = VisorChatModel.LiftRows(float.NaN) == 0f && VisorChatModel.LiftRows(1347.65f) == 0f && VisorChatModel.LiftRows(VisorChatModel.SpineBottomY) == 0f
                && VisorChatModel.LiftRows(1400f) == 0f && Near(VisorChatModel.LiftRows(1300f), 1.068f, 0.01f);
            assert(home,
                $"VC-LIFT2: no limit (NaN), a limit at the chat's home foot 1347.65 or below it on the screen gives no lift; a limit 47.65 px above it gives 1.07 rows (got NaN {VisorChatModel.LiftRows(float.NaN):0.000}, 1347.65 {VisorChatModel.LiftRows(1347.65f):0.000}, 1400 {VisorChatModel.LiftRows(1400f):0.000}, 1300 {VisorChatModel.LiftRows(1300f):0.000}).");
        }

        // Every placement rises with the lift of the same row family: the rows flatten (lean -0.146 at home, -0.053 lifted),
        // the spine and the underline keep their distance from the rows, and the model's Version moves with the lift only.
        private static void LiftRaisesEveryPlacement(Action<bool, string> assert)
        {
            float rows = VisorChatModel.LiftRows(953.49f);
            VisorChatModel settled = Settled(1, false);
            bool homeLean = Near(settled.Shown(0).Slope, -0.146f, 0.002f);
            settled.SetLift(rows);
            VisorChatModel arrives = Model();
            arrives.SetLift(rows);
            arrives.SetLog(Log(Lines, 0, 1), 0f);
            bool lean = homeLean && Near(settled.Shown(0).Slope, -0.053f, 0.002f) && Near(arrives.Shown(0).Slope, -0.053f, 0.002f) && Near(arrives.TypedSlope, -0.053f, 0.002f);

            // Three log rows above the typed row, 12 px letters: the typed baseline at x -32.6, the rows 44.49 px apart there
            // and the caret after three letters at x 7.6.
            VisorChatModel typed = Settled(3, true);
            typed.SetTyped("abc", 3);
            typed.SetLift(rows);
            bool placed = Near(typed.Y(0f, VisorChatModel.TextStart), 942.7f, 0.4f) && Near(typed.Y(typed.Shown(2).RowsUp, VisorChatModel.TextStart), 898.2f, 0.4f)
                && Near(typed.Y(typed.Shown(0).RowsUp, VisorChatModel.TextStart), 809.2f, 0.4f) && Near(typed.CaretX, 7.6f, 0.01f) && Near(typed.CaretY, 940.5f, 0.4f);

            // The spine is the strokes at x -46.2 and the underline one 7 design px below the typed baseline, along its own lean:
            // each keeps the distance it has from the typed baseline at home.
            bool follows = Near(typed.SpineLift, typed.Y(0f, -46.2f) - VisorChatModel.BaselineY(0f, -46.2f), 0.1f);
            const float underRows = -7f / VisorChatModel.RowPitch;
            foreach (float x in new[] { -46.2f, 100f })
            {
                float atHome = VisorChatModel.BaselineY(underRows, x) - VisorChatModel.BaselineY(0f, x);
                float lifted = VisorChatModel.BaselineY(underRows, x) + typed.UnderlineLift + (typed.UnderlineLeanNow - VisorChatModel.UnderlineLean) * x - typed.Y(0f, x);
                follows &= Near(atHome, lifted, 0.02f);
            }

            VisorChatModel version = Model();
            int start = version.Version;
            version.SetLift(2f);
            int moved = version.Version;
            version.SetLift(2f);
            int same = version.Version;
            version.SetLift(0f);
            bool versions = moved != start && same == moved && version.Version != same;
            assert(lean && placed && follows && versions,
                $"VC-LIFT3: a lift of 8.83 rows flattens the bottom row's lean from -0.146 to -0.053 (also for a row that arrives after it), puts the typed baseline at 942.7 and the rows above it 44.49 px apart, the caret at 940.5, and keeps the spine and the underline as far from the rows as at home; the model's Version moves on a lift change and not on an equal one (got lean {lean}, placed {placed} {typed.Y(0f, VisorChatModel.TextStart):0.0}/{typed.CaretY:0.0}, follows {follows}, versions {versions}).");
        }

        // The lift's target (home while the moon card shows) and the tween that carries the chat to it: out-cubic over 0.22 s.
        private static void LiftTargetAndTween(Action<bool, string> assert)
        {
            float rows = VisorChatModel.LiftRows(953.49f);
            bool target = VisorChatModel.LiftTarget(953.49f, true) == 0f && Near(VisorChatModel.LiftTarget(953.49f, false), rows, 1e-4f)
                && VisorChatModel.LiftTarget(float.NaN, false) == 0f && VisorChatModel.LiftTarget(float.NaN, true) == 0f;

            var rise = new Y4NGZUI.ChatLiftTween();
            rise.Retarget(rows);
            bool middle = Near(rise.Step(0.11f), rows * 0.875f, 1e-3f);
            bool early = rise.Step(0.1f) < rows;
            bool arrives = rise.Step(0.02f) == rows;
            var exact = new Y4NGZUI.ChatLiftTween();
            exact.Retarget(rows);
            bool atOnce = exact.Step(0.22f) == rows;

            var fall = new Y4NGZUI.ChatLiftTween();
            fall.Retarget(rows);
            fall.Step(0.22f);
            fall.Retarget(0f);
            bool fallMiddle = Near(fall.Step(0.11f), rows * 0.125f, 1e-3f);
            bool home = fall.Step(0.12f) == 0f;

            var reverse = new Y4NGZUI.ChatLiftTween();
            reverse.Retarget(rows);
            float live = reverse.Step(0.11f);
            reverse.Retarget(0f);
            bool fromLive = Near(reverse.Step(0.11f), live * 0.125f, 1e-3f) && reverse.Step(0.12f) == 0f;
            assert(target && middle && early && arrives && atOnce && fallMiddle && home && fromLive,
                $"VC-LIFT4: the lift's target is 0 while the moon card shows and 8.83 rows for the corner's limit otherwise; the tween is 0.875 of the way at 0.11 s, not there at 0.21 s and exactly there at 0.22 s, returns to 0 the same way, and a reversal half way starts from the live value (got target {target}, middle {middle}, early {early}, arrives {arrives}, at once {atOnce}, fall {fallMiddle}, home {home}, from live {fromLive}).");
        }

        // Whether every vertex at[v] of the stream sits at its authored frame place moved by shift of its column along the lean.
        private static bool Moved(VisorMeshGroup group, int[] at, float[] xs, float[] authored, float[] shift, float lean)
        {
            bool all = true;
            for (int v = 0; v < at.Length; v++)
                all &= At(group.Light, at[v], xs[v / 2] + shift[v / 2], authored[v] + lean * shift[v / 2]);
            return all;
        }

        // A part of ink triangles only, all at the ink alpha 200.
        private static VisorMeshPart Ink(Vector3[] positions, int[] triangles)
        {
            var colours = new Color32[positions.Length];
            var channel = new Vector2[positions.Length];
            for (int v = 0; v < positions.Length; v++)
            {
                colours[v] = new Color32(255, 255, 255, 200);
                channel[v] = new Vector2(0f, VisorMeshPart.InkBand);
            }

            return new VisorMeshPart("chat-typing-line", positions, colours, channel, triangles);
        }

        // Whether the stream's vertex sits at frame px (frameX, frameY) within 0.01.
        private static bool At(VisorMeshStream stream, int vertex, float frameX, float frameY)
        {
            VisorGlassPoseModel.FramePoint(frameX, frameY, out float x, out float y);
            return vertex >= 0 && Near(stream.X[vertex], x, 0.01f) && Near(stream.Y[vertex], y, 0.01f);
        }

        // The stream's vertex at frame px (frameX, frameY); -1 when none is.
        private static int Find(VisorMeshStream stream, float frameX, float frameY)
        {
            for (int i = 0; i < stream.Count; i++)
            {
                if (At(stream, i, frameX, frameY))
                    return i;
            }

            return -1;
        }

        // Whether the model's count rows stand at rest: in place, at the rest levels, no fresh row, no marker, nothing moving.
        private static bool AtRest(VisorChatModel model, int count)
        {
            bool inPlace = model.Count == count;
            for (int i = 0; i < count && inPlace; i++)
                inPlace &= model.Shown(i).RowsUp == count - 1 - i;
            return inPlace && !model.Moving && model.Leaving == null && model.Fresh == null && Rows(model, 0, count, 0.36f, 0.30f, 0f)
                && Near(model.SpineLevel, 0.30f, 1e-3f);
        }

        // ------------------------------------------------------------------------------------------------- helpers

        private static string Say(string name, string text) => $"<color=#FF0000>{name}</color>: <color=#FFFF00>'{text}'</color>";

        private static string Log(string[] entries, int from, int count) => Log(string.Join("\n", entries, from, count));

        private static string Log(params string[] entries) => "\n" + string.Join("\n", entries);

        private static float Measure(string text, in VisorText style) => text.Length * (style.Cap < 13.5f ? NameLetter : TextLetter);

        private static VisorChatModel Model(string ellipsis = "\u2026", float letter = TextLetter)
        {
            var model = new VisorChatModel();
            model.SetMeasure((string text, in VisorText style) => text.Length * (style.Cap < 13.5f ? NameLetter : letter), ellipsis);
            return model;
        }

        // A model with the first rows of Lines at rest and the player typing, its steps ended, the clock before zero.
        private static VisorChatModel Typing(int rows)
        {
            VisorChatModel model = Model();
            model.SetLog(Log(Lines, 0, rows), -2f);
            model.SetTyping(true, -2f);
            model.Step(-1f);
            return model;
        }

        // A model with the first rows of Lines at rest, typing as asked, its steps ended.
        private static VisorChatModel Settled(int rows, bool typing)
        {
            VisorChatModel model = Model();
            model.SetLog(Log(Lines, 0, rows), 0f);
            model.SetTyping(typing, 0f);
            model.Step(1f);
            return model;
        }

        private static string Joined(VisorChatModel model)
        {
            var names = new string[model.Count];
            for (int i = 0; i < names.Length; i++)
                names[i] = model.Shown(i).Name;
            return string.Join(",", names);
        }

        // Shown rows from..from+count: their levels (and the marker's).
        private static bool Rows(VisorChatModel model, int from, int count, float name, float text, float marker)
        {
            bool all = true;
            for (int i = from; i < from + count; i++)
            {
                VisorChatRow row = model.Shown(i);
                all &= Near(row.NameLevel, name, 1e-3f) && Near(row.TextLevel, text, 1e-3f) && Near(row.MarkerLevel, marker, 1e-3f);
            }

            return all;
        }

        // Whether the shown rows, oldest first, are at these places (rows above the bottom slot).
        private static bool Places(VisorChatModel model, params float[] oldestFirst)
        {
            bool all = model.Count == oldestFirst.Length;
            for (int i = 0; i < oldestFirst.Length && i < model.Count; i++)
                all &= Near(model.Shown(i).RowsUp, oldestFirst[i], 1e-3f);
            return all;
        }

        private static float NameWidth(VisorChatRow row) =>
            row.ShownName == null ? 0f : Measure(row.ShownName, new VisorText { Cap = VisorChatModel.NameCap });

        private static bool Near(float a, float b, float tolerance) => Math.Abs(a - b) <= tolerance;
    }
}
