using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx.Configuration;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;
using Y4NGZUI.Themes.Immersive;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// The Immersive control tips column's engine-free model (<see cref="VisorTipColumn"/>, <see cref="VisorTipKey"/>,
    /// <see cref="VisorTipSheet"/>) against the approved picture X7's measurements: the row lines, the cap boxes, the widths,
    /// what each bind shows, the keyboard and pad sets as X7 draws them, the cut cells, the cell table against
    /// <c>hud-sprites.rects.tsv</c>, the rows without a sheet, the inks' alphas, the one picture height, the group alpha, the
    /// rules for rows with no key, no label or no rows, the bottom row being the last line, the start index, the changed
    /// test, the long key names, the hold mark and the Idle Fade "Control tips" row on the column. Texts are measured by a
    /// monospace stand-in (10.918 px a character at cap 12.70, in proportion to the cap, plus the spacing between
    /// characters); every failure names its row.
    /// </summary>
    internal static class VisorTipRows
    {
        internal const string Ellipsis = "\u2026";
        private const string SheetFolder = "runtime-assets/source/ui-themes/sprites/Immersive/";
        private const float HotbarEnd = 1932f; // where the frame hotbar's row ends on its left
        private const float InkMax = 0.95f; // the frame ink's alpha, baked into the sheet and applied to texts

        internal static readonly VisorTextWidth Mono = Width;

        internal static void Run(Action<bool, string> assert)
        {
            RowPlaces(assert);
            CapBox(assert);
            Widths(assert);
            KeyNames(assert);
            KeyboardAgainstPad(assert);
            ThreeSlice(assert);
            CellTable(assert);
            NoSheet(assert);
            Inks(assert);
            PictureHeight(assert);
            GroupAlpha(assert);
            NoKey(assert);
            EmptyLabel(assert);
            EmptyAndBounds(assert);
            BottomIsLast(assert);
            StartIndex(assert);
            ChangedTest(assert);
            LongKeyNames(assert);
            HoldMark(assert);
            IdleFadeRow(assert);
            ScopeLeavesSettings(assert);
        }

        // -------------------------------------------------------------------------------------------------------- TP-1

        private static void RowPlaces(Action<bool, string> assert)
        {
            (int Rows, float Top)[] sets = { (1, 1329.3f), (4, 1181.0f), (7, 1032.6f), (12, 785.5f) };
            foreach ((int rows, float top) in sets)
            {
                VisorTipColumn column = Plain(rows);
                float bottom = column.Row(rows - 1).Label.Y;
                float highest = column.Row(0).Label.Y;
                assert(column.Count == rows && Near(bottom, 1329.3f, 0.3f),
                    $"TP-1: in a set of {rows} rows the bottom row's baseline at the right edge must be 1329.3 (got {bottom}).");
                assert(Near(highest, top, 0.3f),
                    $"TP-1: in a set of {rows} rows the top row's baseline at the right edge must be {top} (got {highest}).");
                assert(column.Row(0).Label.Text == "LINE 0" && column.Row(0).FromBottom == rows - 1 && column.Row(rows - 1).FromBottom == 0,
                    $"TP-1: in a set of {rows} rows the first line must be the top row and the last the bottom row.");
            }

            VisorTipColumn twelve = Plain(12);
            bool pitchEdge = true;
            for (int i = 1; i < 12; i++)
                pitchEdge &= Near(twelve.Row(i).Label.Y - twelve.Row(i - 1).Label.Y, 49.44f, 0.3f);
            assert(pitchEdge, "TP-1: neighbouring rows must stand 49.44 apart at the right edge.");

            bool pitch2300 = true;
            for (int k = 0; k < 11; k++)
                pitch2300 &= Near(VisorTipColumn.BaselineY(k, 2300f) - VisorTipColumn.BaselineY(k + 1, 2300f), 46.07f, 0.3f);
            assert(pitch2300, "TP-1: neighbouring rows must stand 46.07 apart at x 2300.");

            float[] at2300 = { 1287.6f, 1241.6f, 1195.5f, 1149.4f, 1103.4f, 1057.3f, 1011.2f, 965.2f, 919.1f, 873.0f, 827.0f, 780.9f };
            bool table2300 = true;
            for (int k = 0; k < 12; k++)
                table2300 &= Near(VisorTipColumn.BaselineY(k, 2300f), at2300[k], 0.3f);
            assert(table2300, "TP-1: the twelve baselines at x 2300 must be 1287.6 up to 780.9 (the measured table).");

            assert(Near(twelve.Row(11).Label.Slope, 0.1427f, 0.0005f) && Near(twelve.Row(0).Label.Slope, 0.0156f, 0.0005f),
                $"TP-1: the bottom row's slope must be 0.1427 and the twelfth's 0.0156 (got {twelve.Row(11).Label.Slope} and {twelve.Row(0).Label.Slope}).");

            VisorTipColumn many = Plain(14);
            assert(many.Count == 12 && many.Row(0).Label.Text == "LINE 0" && many.Row(11).Label.Text == "LINE 11",
                "TP-1: a set of 14 lines must keep the first 12.");
        }

        // -------------------------------------------------------------------------------------------------------- TP-2

        private static void CapBox(Action<bool, string> assert)
        {
            VisorTipColumn column = Column(true, Kb12());
            ref readonly VisorTipRow top = ref column.Row(0);
            ref readonly VisorTipPicture g = ref top.Picture;
            float centre = (g.InkLeft + g.InkRight) / 2f;
            assert(top.HasPicture && g.Cell == VisorTipCell.Keycap && g.Text.Text == "G" && Near(g.InkRight, 2592.1f, 0.05f),
                $"TP-2: the twelfth row's G cap must end at x 2592.1 (got {g.InkRight}).");
            assert(Near(g.InkTop(centre), 756.7f, 0.3f) && Near(g.InkBottom(centre), 794.5f, 0.3f),
                $"TP-2: the twelfth row's G cap must run from y 756.7 to 794.5 (got {g.InkTop(centre)} to {g.InkBottom(centre)}).");
            assert(Near(g.InkBottom(g.InkRight) - g.InkTop(g.InkRight), 37.8f, 0.3f),
                $"TP-2: a cap must be 37.8 tall at the right edge (got {g.InkBottom(g.InkRight) - g.InkTop(g.InkRight)}).");
            assert(Near(g.InkRight - g.InkLeft, 28.2f, 0.05f), $"TP-2: a G cap must be 28.2 wide (got {g.InkRight - g.InkLeft}).");
            assert(Near(g.InkLeft - top.Label.X, 15.18f, 0.02f),
                $"TP-2: the label's right end must be 15.18 left of the cap (got {g.InkLeft - top.Label.X}).");
            assert(top.Label.Text == "DROP SHOTGUN" && Near(top.Label.X, 2546.0f + 2.7f, 0.3f),
                $"TP-2: DROP SHOTGUN's label must end at x 2548.7, 2.7 past the picture's ink end 2546.0 (got {top.Label.X}).");
            assert(Near(top.Label.Y, 784.8f, 0.3f), $"TP-2: DROP SHOTGUN's baseline at its end must be 784.8 (got {top.Label.Y}).");

            ref readonly VisorTipPicture f = ref column.Row(11).Picture;
            float fc = (f.InkLeft + f.InkRight) / 2f;
            assert(Near(f.InkTop(fc), 1298.7f, 0.3f) && Near(f.InkBottom(fc), 1336.5f, 0.3f),
                $"TP-2: the bottom row's F cap must run from y 1298.7 to 1336.5 (got {f.InkTop(fc)} to {f.InkBottom(fc)}).");

            ref readonly VisorTipPicture mouse = ref column.Row(1).Picture;
            float mc = (mouse.InkLeft + mouse.InkRight) / 2f;
            assert(mouse.Cell == VisorTipCell.MouseL && Near(mouse.InkTop(mc), 805.9f, 0.3f) && Near(mouse.InkBottom(mc), 843.9f, 0.3f),
                $"TP-2: the FIRE mouse picture must run from y 805.9 to 843.9 (got {mouse.InkTop(mc)} to {mouse.InkBottom(mc)}).");

            VisorTipColumn pad = Column(true, Pad12());
            ref readonly VisorTipPicture ring = ref pad.Row(0).Picture;
            float rc = (ring.InkLeft + ring.InkRight) / 2f;
            assert(ring.Cell == VisorTipCell.Ring && ring.Text.Text == "B" && Near(ring.InkTop(rc), 756.7f, 0.3f) && Near(ring.InkBottom(rc), 794.4f, 0.3f),
                $"TP-2: the twelfth row's ring B must run from y 756.7 to 794.4 (got {ring.InkTop(rc)} to {ring.InkBottom(rc)}).");

            ref readonly VisorTipPicture pill = ref pad.Row(6).Picture;
            float pc = (pill.InkLeft + pill.InkRight) / 2f;
            assert(pill.Cell == VisorTipCell.Pill && Near(pill.InkTop(pc), 1057.6f, 0.3f) && Near(pill.InkBottom(pc), 1083.8f, 0.3f)
                && Near(pill.InkBottom(pill.InkRight) - pill.InkTop(pill.InkRight), 26.17f, 0.3f),
                $"TP-2: the PLAYER MENU bumper must run from y 1057.6 to 1083.8 and be 26.17 tall at the right edge (got {pill.InkTop(pc)} to {pill.InkBottom(pc)}).");
        }

        // -------------------------------------------------------------------------------------------------------- TP-3

        private static void Widths(Action<bool, string> assert)
        {
            // The stand-in's advances scale with the cap; the script's integer advances give the trigger 40.38.
            float backtick = InkWidth("", "`", "<Keyboard>/backquote", false);
            float mouse4 = InkWidth("", "Mouse 4", "<Mouse>/backButton", false);
            float trigger = InkWidth("", "RT", "<Gamepad>/rightTrigger", false);
            float bumper = InkWidth("", "LB", "<Gamepad>/leftShoulder", false);
            float mouse = InkWidth("", "LMB", "<Mouse>/leftButton", false);
            float numPeriod = InkWidth("", ".", "<Keyboard>/numpadPeriod", false);
            float semicolon = InkWidth("", ";", "<Keyboard>/semicolon", false);
            assert(Near(backtick, 106.3f, 0.1f), $"TP-3: a BACKTICK cap must be 106.3 wide (got {backtick}).");
            assert(Near(mouse4, 83.4f, 0.1f), $"TP-3: a MOUSE4 cap must be 83.4 wide (got {mouse4}).");
            assert(Near(trigger, 40.38f, 0.3f), $"TP-3: the RT trigger must be 40.38 wide (got {trigger}).");
            assert(Near(bumper, 40.38f, 0.3f), $"TP-3: the LB bumper must be 40.38 wide (got {bumper}).");
            assert(Near(mouse, 20.61f, 0.01f), $"TP-3: the mouse picture must be 20.61 wide (got {mouse}).");
            assert(Near(numPeriod, 129.25f, 0.1f), $"TP-3: a NUM PERIOD cap must be 129.25 wide (got {numPeriod}).");
            assert(Near(semicolon, 117.79f, 0.1f), $"TP-3: a SEMICOLON cap must be 117.79 wide (got {semicolon}).");

            VisorTipColumn longest = One("Turn safety off", ";", "<Keyboard>/semicolon", false);
            float left = longest.Row(0).Label.X - longest.Row(0).LabelWidth;
            assert(left <= 2273.1f && left >= 2273.1f - 2f,
                $"TP-3: TURN SAFETY OFF with SEMICOLON must start its label at x 2273.1 (got {left}).");
            VisorTipColumn period = One("Turn safety off", ".", "<Keyboard>/numpadPeriod", false);
            float periodLeft = period.Row(0).Label.X - period.Row(0).LabelWidth;
            assert(periodLeft <= 2261.7f && periodLeft >= 2261.7f - 2f,
                $"TP-3: TURN SAFETY OFF with NUM PERIOD must start its label at x 2261.7 (got {periodLeft}).");

            VisorTipColumn emote = One("Emote wheel", "`", "<Keyboard>/backquote", false);
            float emoteLeft = emote.Row(0).Label.X - emote.Row(0).LabelWidth;
            assert(emoteLeft <= 2336.0f && emoteLeft >= 2336.0f - 2f,
                $"TP-3: EMOTE WHEEL with BACKTICK must start its label at x 2336.0 (got {emoteLeft}).");

            var widest = new ControlTipRow[12];
            for (int i = 0; i < widest.Length; i++)
                widest[i] = Tip("Turn safety off", ".", "<Keyboard>/numpadPeriod", false);
            VisorTipColumn wide = Column(true, widest);
            bool has = wide.Bounds(out float boundsLeft, out _, out float boundsRight, out _);
            assert(has && boundsLeft > HotbarEnd, $"TP-3: twelve of the widest rows must stay right of the hotbar's end, x 1932 (left end {boundsLeft}).");
            assert(has && Near(boundsRight, 2592.1f + 3f, 0.01f),
                $"TP-3: the column's right end must be the pictures' edge 2592.1 plus the cover's 3 px margin (got {boundsRight}).");
        }

        // -------------------------------------------------------------------------------------------------------- TP-4

        private static void KeyNames(Action<bool, string> assert)
        {
            (string Path, string Token, string Word)[] words =
            {
                ("<Keyboard>/backquote", "`", "BACKTICK"), ("<Keyboard>/quote", "'", "QUOTE"), ("<Keyboard>/comma", ",", "COMMA"),
                ("<Keyboard>/period", ".", "PERIOD"), ("<Keyboard>/semicolon", ";", "SEMICOLON"), ("<Keyboard>/slash", "/", "SLASH"),
                ("<Keyboard>/backslash", "\\", "BACKSLASH"), ("<Keyboard>/leftBracket", "[", "L BRACKET"),
                ("<Keyboard>/rightBracket", "]", "R BRACKET"), ("<Keyboard>/minus", "-", "MINUS"), ("<Keyboard>/equals", "=", "EQUALS"),
                ("<Keyboard>/numpadDivide", "/", "NUM SLASH"), ("<Keyboard>/numpadMultiply", "*", "NUM STAR"),
                ("<Keyboard>/numpadMinus", "-", "NUM MINUS"), ("<Keyboard>/numpadPlus", "+", "NUM PLUS"),
                ("<Keyboard>/numpadPeriod", ".", "NUM PERIOD"), ("<Keyboard>/numpadEquals", "=", "NUM EQUALS"),
            };
            foreach ((string path, string token, string word) in words)
                Shows(assert, token, path, false, VisorTipCell.Keycap, word);

            Shows(assert, ";", "<Keyboard>/oem1", false, VisorTipCell.Keycap, "SEMICOLON");
            Shows(assert, "^", "<Keyboard>/oem1", false, VisorTipCell.Keycap, "OEM1");
            Shows(assert, "\u00a7", "<Keyboard>/backquote", false, VisorTipCell.Keycap, "BACKQUOTE");
            Shows(assert, "^", null, false, VisorTipCell.Keycap, "^");

            Shows(assert, "g", "<Keyboard>/g", false, VisorTipCell.Keycap, "G");
            Shows(assert, "1", "<Keyboard>/1", false, VisorTipCell.Keycap, "1");
            Shows(assert, "Space", "<Keyboard>/space", false, VisorTipCell.Keycap, "SPACE");
            Shows(assert, "Left Shift", "<Keyboard>/leftShift", false, VisorTipCell.Keycap, "LEFT SHIFT");
            Shows(assert, "Tab", "<Keyboard>/tab", false, VisorTipCell.Keycap, "TAB");
            Shows(assert, "F1", "<Keyboard>/f1", false, VisorTipCell.Keycap, "F1");
            foreach (string letter in new[] { "W", "A", "S", "D" })
                Shows(assert, letter, "<Keyboard>/" + letter.ToLowerInvariant(), false, VisorTipCell.Keycap, letter);

            Shows(assert, "LMB", "<Mouse>/leftButton", false, VisorTipCell.MouseL, null);
            Shows(assert, "RMB", "<Mouse>/rightButton", false, VisorTipCell.MouseR, null);
            Shows(assert, "MMB", "<Mouse>/middleButton", false, VisorTipCell.MouseM, null);
            Shows(assert, "Back", "<Mouse>/backButton", false, VisorTipCell.Keycap, "MOUSE4");
            Shows(assert, "Forward", "<Mouse>/forwardButton", false, VisorTipCell.Keycap, "MOUSE5");

            Shows(assert, "South", "<Gamepad>/buttonSouth", true, VisorTipCell.Ring, "A");
            Shows(assert, "East", "<Gamepad>/buttonEast", true, VisorTipCell.Ring, "B");
            Shows(assert, "West", "<Gamepad>/buttonWest", true, VisorTipCell.Ring, "X");
            Shows(assert, "North", "<Gamepad>/buttonNorth", true, VisorTipCell.Ring, "Y");
            Shows(assert, "LT", "<Gamepad>/leftTrigger", true, VisorTipCell.Trig, "LT");
            Shows(assert, "RT", "<Gamepad>/rightTrigger", true, VisorTipCell.Trig, "RT");
            Shows(assert, "LB", "<Gamepad>/leftShoulder", true, VisorTipCell.Pill, "LB");
            Shows(assert, "RB", "<Gamepad>/rightShoulder", true, VisorTipCell.Pill, "RB");
            Shows(assert, "Up", "<Gamepad>/dpad/up", true, VisorTipCell.DpadUp, null);
            Shows(assert, "Down", "<Gamepad>/dpad/down", true, VisorTipCell.DpadDown, null);
            Shows(assert, "Left", "<Gamepad>/dpad/left", true, VisorTipCell.DpadLeft, null);
            Shows(assert, "Right", "<Gamepad>/dpad/right", true, VisorTipCell.DpadRight, null);
            Shows(assert, "Left Stick", "<Gamepad>/leftStick", true, VisorTipCell.Stick, "L");
            Shows(assert, "Left Stick Press", "<Gamepad>/leftStickPress", true, VisorTipCell.Stick, "L");
            Shows(assert, "Left Stick Up", "<Gamepad>/leftStick/up", true, VisorTipCell.Stick, "L");
            Shows(assert, "Right Stick", "<Gamepad>/rightStick", true, VisorTipCell.Stick, "R");
            Shows(assert, "Right Stick Left", "<Gamepad>/rightStick/left", true, VisorTipCell.Stick, "R");
            Shows(assert, "Button 9", "<Gamepad>/start", true, VisorTipCell.Keycap, "BUTTON 9");
            foreach (string layout in new[] { "XInputController", "DualShockGamepad", "DualSenseGamepad", "SwitchProControllerHID" })
            {
                Shows(assert, "South", "<" + layout + ">/buttonSouth", true, VisorTipCell.Ring, "A");
                Shows(assert, "Up", "<" + layout + ">/dpad/up", true, VisorTipCell.DpadUp, null);
                Shows(assert, "RT", "<" + layout + ">/rightTrigger", true, VisorTipCell.Trig, "RT");
                Shows(assert, "Right Stick", "<" + layout + ">/rightStick/x", true, VisorTipCell.Stick, "R");
            }

            Shows(assert, "TAB", null, false, VisorTipCell.Keycap, "TAB");
            Shows(assert, "ESC", null, false, VisorTipCell.Keycap, "ESC");
            Shows(assert, "LEFT/RIGHT", null, false, VisorTipCell.Keycap, "LEFT/RIGHT");
            Shows(assert, "Start", null, true, VisorTipCell.Keycap, "START");
            Shows(assert, "`", null, false, VisorTipCell.Keycap, "BACKTICK");
            Shows(assert, "LMB", null, false, VisorTipCell.MouseL, null);
            Shows(assert, "rmb", null, true, VisorTipCell.MouseR, null);
            Shows(assert, "MMB", null, false, VisorTipCell.MouseM, null);
            Shows(assert, "D-pad up", null, true, VisorTipCell.DpadUp, null);
            Shows(assert, "d-pad DOWN", null, true, VisorTipCell.DpadDown, null);
            Shows(assert, "D-pad left", null, true, VisorTipCell.DpadLeft, null);
            Shows(assert, "D-pad right", null, true, VisorTipCell.DpadRight, null);
            Shows(assert, "D-pad up", null, false, VisorTipCell.Keycap, "D-PAD UP");
            Shows(assert, "R-Trigger", null, true, VisorTipCell.Trig, "RT");
            Shows(assert, "L-Trigger", null, true, VisorTipCell.Trig, "LT");
            Shows(assert, "RT", null, true, VisorTipCell.Trig, "RT");
            Shows(assert, "LT", null, true, VisorTipCell.Trig, "LT");
            Shows(assert, "RB", null, true, VisorTipCell.Pill, "RB");
            Shows(assert, "LB", null, true, VisorTipCell.Pill, "LB");
            Shows(assert, "RB", null, false, VisorTipCell.Keycap, "RB");
            Shows(assert, "Y", null, true, VisorTipCell.Ring, "Y");
            Shows(assert, "Y", null, false, VisorTipCell.Keycap, "Y");
            Shows(assert, "a", null, true, VisorTipCell.Ring, "A");

            assert(!VisorTipKey.Of(null, "<Keyboard>/g", false).Shown && !VisorTipKey.Of(string.Empty, null, true).Shown,
                "TP-4: a row with no token must show no picture.");
        }

        private static void Shows(Action<bool, string> assert, string token, string path, bool pad, VisorTipCell cell, string text)
        {
            VisorTipKey key = VisorTipKey.Of(token, path, pad);
            string rule = cell == VisorTipCell.Ring && path != null ? ", the ring's letter by button position (south A, east B, west X, north Y) on every pad" : string.Empty;
            assert(key.Shown && key.Cell == cell && key.Text == text,
                $"TP-4: token '{token}' on path '{path ?? "(none)"}'{(pad ? " with a pad" : string.Empty)} must show {cell} {text ?? "(no text)"}{rule} "
                + $"(got {(key.Shown ? key.Cell + " " + (key.Text ?? "(no text)") : "nothing")}).");
        }

        // -------------------------------------------------------------------------------------------------------- TP-5

        private static void KeyboardAgainstPad(Action<bool, string> assert)
        {
            VisorTipColumn keyboard = Column(true, Kb4());
            ExpectRow(assert, "keyboard", keyboard, 0, "DROP SHOTGUN", VisorTipCell.Keycap, "G");
            ExpectRow(assert, "keyboard", keyboard, 1, "FIRE", VisorTipCell.MouseL, null);
            ExpectRow(assert, "keyboard", keyboard, 2, "RELOAD", VisorTipCell.Keycap, "E");
            ExpectRow(assert, "keyboard", keyboard, 3, "TURN SAFETY OFF", VisorTipCell.Keycap, "Q");

            VisorTipColumn pad = Column(true, Pad4());
            ExpectRow(assert, "pad", pad, 0, "DROP SHOTGUN", VisorTipCell.Ring, "B");
            ExpectRow(assert, "pad", pad, 1, "FIRE", VisorTipCell.Trig, "RT");
            ExpectRow(assert, "pad", pad, 2, "RELOAD", VisorTipCell.DpadUp, null);
            ExpectRow(assert, "pad", pad, 3, "TURN SAFETY OFF", VisorTipCell.DpadDown, null);

            ref readonly VisorTipPicture g = ref keyboard.Row(0).Picture;
            ref readonly VisorTipPicture e = ref keyboard.Row(2).Picture;
            ref readonly VisorTipPicture q = ref keyboard.Row(3).Picture;
            float gc = (g.InkLeft + g.InkRight) / 2f;
            float ec = (e.InkLeft + e.InkRight) / 2f;
            float qc = (q.InkLeft + q.InkRight) / 2f;
            assert(Near(g.InkTop(gc), 1150.9f, 0.3f) && Near(g.InkBottom(gc), 1188.7f, 0.3f),
                $"TP-5: the four-row set's G cap must run from y 1150.9 to 1188.7 (got {g.InkTop(gc)} to {g.InkBottom(gc)}).");
            assert(Near(e.InkTop(ec), 1249.4f, 0.3f) && Near(e.InkBottom(ec), 1287.3f, 0.3f),
                $"TP-5: the four-row set's E cap must run from y 1249.4 to 1287.3 (got {e.InkTop(ec)} to {e.InkBottom(ec)}).");
            assert(Near(q.InkTop(qc), 1298.7f, 0.3f) && Near(q.InkBottom(qc), 1336.5f, 0.3f),
                $"TP-5: the four-row set's Q cap must run from y 1298.7 to 1336.5 (got {q.InkTop(qc)} to {q.InkBottom(qc)}).");

            var column = new VisorTipColumn();
            ControlTipRow[] rows = Kb4();
            bool first = Fill(column, true, rows);
            int version = column.Version;
            long before = GC.GetAllocatedBytesForCurrentThread();
            bool again = Fill(column, true, rows);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            assert(first && !again && column.Version == version,
                "TP-5: the same rows given twice must report no change and keep the version.");
            assert(allocated == 0, $"TP-5: handing the column the same rows again must allocate nothing (allocated {allocated} bytes).");

            ControlTipRow[] changed = Kb4();
            changed[0] = Tip("Drop shotgun", "H", "<Keyboard>/h", false);
            assert(Fill(column, true, changed) && column.Version == version + 1 && column.Row(0).Picture.Text.Text == "H",
                "TP-5: a changed path (G to H) must report a change, move the version and show the new key.");
            assert(Fill(column, false, changed) && !column.Row(0).HasPicture, "TP-5: turning the sheet off must report a change and draw no picture.");
        }

        private static void ExpectRow(Action<bool, string> assert, string set, VisorTipColumn column, int index, string label, VisorTipCell cell, string text)
        {
            ref readonly VisorTipRow row = ref column.Row(index);
            string rule = cell == VisorTipCell.Ring ? ", the ring's letter by button position (south A, east B, west X, north Y)" : string.Empty;
            assert(row.Label.Text == label && row.HasPicture && row.Picture.Cell == cell && row.Picture.Text.Text == text,
                $"TP-5: the {set} set's row {index} must be {label} with {cell} {text ?? "(no text)"}{rule} "
                + $"(got {row.Label.Text} with {Shown(in row)}).");
        }

        // -------------------------------------------------------------------------------------------------------- TP-6

        private static void ThreeSlice(Action<bool, string> assert)
        {
            const float Margin = 16 * 0.5423f;
            VisorTipColumn backtick = One("Emote wheel", "`", "<Keyboard>/backquote", false);
            VisorTipColumn g = One("Drop shotgun", "G", "<Keyboard>/g", false);
            ref readonly VisorTipPicture bp = ref backtick.Row(0).Picture;
            ref readonly VisorTipPicture gp = ref g.Row(0).Picture;
            assert(bp.QuadCount == 3 && gp.QuadCount == 3, "TP-6: a key cap must be drawn in three quads.");

            ref readonly VisorTipQuad b0 = ref backtick.Quad(bp.FirstQuad);
            ref readonly VisorTipQuad b1 = ref backtick.Quad(bp.FirstQuad + 1);
            ref readonly VisorTipQuad b2 = ref backtick.Quad(bp.FirstQuad + 2);
            ref readonly VisorTipQuad g0 = ref g.Quad(gp.FirstQuad);
            ref readonly VisorTipQuad g1 = ref g.Quad(gp.FirstQuad + 1);
            ref readonly VisorTipQuad g2 = ref g.Quad(gp.FirstQuad + 2);
            assert(b0.U1 - b0.U0 == 32f && b2.U1 - b2.U0 == 32f && Near(b0.X1 - b0.X0, 17.35f, 0.01f) && Near(b2.X1 - b2.X0, 17.35f, 0.01f),
                $"TP-6: a BACKTICK cap's end slices must keep 32 texels, 17.35 px, each (got {b0.U1 - b0.U0} and {b2.U1 - b2.U0} texels, {b0.X1 - b0.X0} and {b2.X1 - b2.X0} px).");
            assert(b1.U1 - b1.U0 == 20f && g1.U1 - g1.U0 == 20f,
                "TP-6: the middle slice of a key cap must show texels 32 to 52 however wide the cap is.");
            assert(Near((b1.X1 - b1.X0) - (g1.X1 - g1.X0), (bp.InkRight - bp.InkLeft) - (gp.InkRight - gp.InkLeft), 0.01f)
                && Near(g1.X1 - g1.X0, 10.85f, 0.01f),
                $"TP-6: only the middle slice must grow with the cap: a G cap's is 10.85 px, a BACKTICK cap's wider by the caps' difference (got {g1.X1 - g1.X0} and {b1.X1 - b1.X0}).");

            assert(g0.U0 == 14f && g0.U1 == g1.U0 && g1.U1 == g2.U0 && g2.U1 == 98f && g0.V0 == 4f && g0.V1 == 88f && g2.V1 == 88f,
                $"TP-6: a plain G cap's three quads must tile its 84 texels, x 14 to 98 and y 4 to 88 (got {g0.U0} to {g2.U1}).");
            assert(Near(g0.X0, gp.InkLeft - Margin, 0.01f) && Near(g2.X1, gp.InkRight + Margin, 0.01f),
                $"TP-6: a cap's quads must reach 8.68 px past its ink box on both sides (got {gp.InkLeft - g0.X0} and {g2.X1 - gp.InkRight}).");

            ref readonly VisorTipQuad edge = ref g2;
            assert(Near(edge.TopAt(2592f), 1329.3f - 39.26f - 1f, 0.3f) && Near(edge.BottomAt(2592f), 1329.3f + 21.81f - 1f, 0.3f),
                $"TP-6: a cell on the bottom row must span 39.26 above to 21.81 below the line at x 2592, 1 px high (got {edge.TopAt(2592f) - 1329.3f} to {edge.BottomAt(2592f) - 1329.3f}).");

            VisorTipColumn full = Column(true, Kb12());
            VisorTipColumn pad = Column(true, Pad12());
            bool tiles = TilesEveryPicture(full) && TilesEveryPicture(pad);
            assert(tiles, "TP-6: every picture's quads must tile: each starts where the last ended in x, in both edges' y and in the texels, with no overlap or gap.");
        }

        private static bool TilesEveryPicture(VisorTipColumn column)
        {
            const float Margin = 16 * 0.5423f;
            for (int i = 0; i < column.Count; i++)
            {
                ref readonly VisorTipRow row = ref column.Row(i);
                if (!row.HasPicture)
                    continue;

                ref readonly VisorTipPicture p = ref row.Picture;
                VisorTipCellRect rect = VisorTipSheet.Of(p.Cell);
                ref readonly VisorTipQuad first = ref column.Quad(p.FirstQuad);
                ref readonly VisorTipQuad last = ref column.Quad(p.FirstQuad + p.QuadCount - 1);
                if (!Near(first.X0, p.InkLeft - Margin, 0.01f) || !Near(last.X1, p.InkRight + Margin, 0.01f)
                    || first.U0 != rect.X || last.U1 != rect.X + rect.W || first.V0 != rect.Y || first.V1 != rect.Y + rect.H)
                    return false;

                for (int q = 1; q < p.QuadCount; q++)
                {
                    ref readonly VisorTipQuad a = ref column.Quad(p.FirstQuad + q - 1);
                    ref readonly VisorTipQuad b = ref column.Quad(p.FirstQuad + q);
                    if (!Near(a.X1, b.X0, 0.001f) || !Near(a.TopY1, b.TopY0, 0.001f) || !Near(a.BottomY1, b.BottomY0, 0.001f) || a.U1 != b.U0
                        || a.X1 <= a.X0)
                        return false;
                }
            }

            return true;
        }

        // -------------------------------------------------------------------------------------------------------- TP-7

        private static void CellTable(Action<bool, string> assert)
        {
            string rects = Locate(SheetFolder + "hud-sprites.rects.tsv");
            string png = Locate(SheetFolder + "hud-sprites.png");
            assert(rects != null && png != null, "TP-7: hud-sprites.rects.tsv and hud-sprites.png must be found under runtime-assets/source/ui-themes/sprites/Immersive.");
            if (rects == null || png == null)
                return;

            var lines = new List<string[]>();
            foreach (string line in File.ReadAllLines(rects))
            {
                if (line.Length > 0 && line[0] != '#')
                    lines.Add(line.Split('\t'));
            }

            var differences = new List<string>();
            bool verticalBorders = false;
            for (int i = 0; i < lines.Count && i < VisorTipSheet.Count; i++)
            {
                string[] f = lines[i];
                VisorTipCellRect c = VisorTipSheet.At(i);
                if (f[0] != c.Name || int.Parse(f[1]) != c.X || int.Parse(f[2]) != c.Y || int.Parse(f[3]) != c.W || int.Parse(f[4]) != c.H
                    || int.Parse(f[5]) != c.BorderLeft || int.Parse(f[7]) != c.BorderRight)
                    differences.Add($"{c.Name} ({string.Join(" ", f, 0, 8)})");
                verticalBorders |= int.Parse(f[6]) != 0 || int.Parse(f[8]) != 0;
            }

            assert(lines.Count == VisorTipSheet.Count, $"TP-7: the cell table must hold the file's {lines.Count} cells (holds {VisorTipSheet.Count}).");
            assert(differences.Count == 0, "TP-7: the cell table must equal hud-sprites.rects.tsv; it differs at " + string.Join("; ", differences) + ".");
            assert(!verticalBorders, "TP-7: no cell of the file may have a vertical border, which the model does not slice.");

            byte[] header = new byte[24];
            using (FileStream stream = File.OpenRead(png))
                stream.Read(header, 0, header.Length);
            int width = header[16] << 24 | header[17] << 16 | header[18] << 8 | header[19];
            int height = header[20] << 24 | header[21] << 16 | header[22] << 8 | header[23];
            assert(width == VisorTipSheet.Width && height == VisorTipSheet.Height,
                $"TP-7: the sheet must be 512 x 256 texels, as hud-sprites.png is (png {width} x {height}).");
        }

        private static string Locate(string relative)
        {
            for (string directory = AppContext.BaseDirectory; !string.IsNullOrEmpty(directory); directory = Path.GetDirectoryName(directory))
            {
                string candidate = Path.Combine(directory, relative);
                if (File.Exists(candidate))
                    return candidate;
            }

            return null;
        }

        // -------------------------------------------------------------------------------------------------------- TP-8

        private static void NoSheet(Action<bool, string> assert)
        {
            ControlTipRow[] lines =
            {
                Tip("Drop shotgun", "G", "<Keyboard>/g", false),
                Tip("Hands full", null, null, false),
                Tip("Open door", "E", "<Keyboard>/e", false, true),
                Tip("Cancel", string.Empty, "<Keyboard>/g", false),
            };
            VisorTipColumn column = Column(false, lines);
            bool plain = column.Count == 4 && column.QuadCount == 0;
            for (int i = 0; i < 4; i++)
                plain &= !column.Row(i).HasPicture && Near(column.Row(i).Label.X, 2592.1f, 0.001f);
            assert(plain, "TP-8: without the sheet every row must be plain text with no picture and no quad, ending at the edge 2592.1.");
            assert(column.Row(0).Label.Text == "DROP SHOTGUN : [G]" && column.Row(1).Label.Text == "HANDS FULL"
                && column.Row(2).Label.Text == "OPEN DOOR : [E] (HOLD)" && column.Row(3).Label.Text == "CANCEL",
                $"TP-8: without the sheet each row must be its line in capitals, LABEL : [TOKEN] with (HOLD) after a hold row's, a row with no token its label alone (got {column.Row(0).Label.Text}, {column.Row(1).Label.Text}, {column.Row(2).Label.Text}, {column.Row(3).Label.Text}).");

            VisorTipColumn bare = Column(false, new[] { Tip(string.Empty, "Q", "<Keyboard>/q", false), Tip(null, "Q", "<Keyboard>/q", false, true) });
            assert(bare.Count == 2 && bare.Row(0).Label.Text == "[Q]" && bare.Row(1).Label.Text == "[Q] (HOLD)"
                && !bare.Row(0).HasPicture && !bare.Row(1).HasPicture,
                $"TP-8: without the sheet a row with a token and no label must read [TOKEN], with (HOLD) after a hold row's (got {bare.Row(0).Label.Text}, {bare.Row(1).Label.Text}).");

            string sixty = new string('x', 60);
            foreach (bool sheet in new[] { false, true })
            {
                VisorTipColumn cut = Column(sheet, new[] { Tip(sixty, sheet ? "G" : null, sheet ? "<Keyboard>/g" : null, false) });
                string shown = cut.Row(0).Label.Text;
                float width = Width(shown, VisorTipsTable.Label);
                assert(shown.EndsWith(Ellipsis, StringComparison.Ordinal) && shown.Length < sixty.Length && width <= 314f && width > 314f - 14f,
                    $"TP-8: a 60-character label {(sheet ? "with the sheet" : "without it")} must be cut with an ellipsis to at most 314 px (got '{shown}' at {width}).");
                assert(cut.Row(0).LabelWidth <= 314f && Near(cut.Row(0).LabelWidth, width, 0.001f),
                    "TP-8: a cut label's width must be the cut text's measured width.");
            }

            VisorTipColumn fits = One("Turn safety off", null, null, false);
            assert(fits.Row(0).Label.Text == "TURN SAFETY OFF", "TP-8: a label that fits 314 px must be kept whole.");
        }

        // -------------------------------------------------------------------------------------------------------- TP-9

        private static void Inks(Action<bool, string> assert)
        {
            // X7-measurements.md section 4: labels at level 0.74 reach alpha 0.703, key letters at level 1.0 0.95, and the
            // sprites' tint is the ink at 1.0 over the sheet's 0.95 premultiplied light (a cap's fill 0.95).
            VisorTipColumn keyboard = Column(true, Kb12());
            VisorTipColumn pad = Column(true, Pad12());
            assert(Near(VisorTipsTable.TextFinalAlpha(keyboard.Row(0).Label.Level), 0.703f, 0.001f) && Near(keyboard.Row(0).Label.Level, 0.74f, 0.0001f),
                $"TP-9: a row label must be level 0.74 and draw at alpha 0.703 (got {keyboard.Row(0).Label.Level} and {VisorTipsTable.TextFinalAlpha(keyboard.Row(0).Label.Level)}).");
            assert(Near(keyboard.Row(0).Picture.Text.Level, 1f, 0.0001f) && Near(VisorTipsTable.TextFinalAlpha(keyboard.Row(0).Picture.Text.Level), 0.95f, 0.001f),
                "TP-9: a key letter must be level 1.0 and draw at alpha 0.95.");
            bool letters = true;
            foreach (int row in new[] { 0, 1, 5, 6 })
                letters &= Near(VisorTipsTable.TextFinalAlpha(pad.Row(row).Picture.Text.Level), 0.95f, 0.001f);
            assert(letters, "TP-9: a ring's letter, a trigger's, a stick's and a bumper's must draw at alpha 0.95.");

            // VisorTipSheetGraphic.Create tints every picture with VisorTipColumn.PictureTint.
            var tint = VisorTipColumn.PictureTint;
            float drawn = tint.a * VisorTipsTable.SheetInkAlpha;
            assert(Near(tint.a, 1f, 0.0001f) && Near(drawn, InkMax, 0.001f) && Near(VisorTipsTable.SheetInkAlpha, InkMax, 0.001f),
                $"TP-9: a picture must draw at alpha 0.95, the pictures' tint 1.0 over the sheet's baked 0.95, not 0.9025 (got the tint {tint.a} over {VisorTipsTable.SheetInkAlpha}, {drawn}).");
            assert(tint.r == ImmersiveStyle.Frame.r / 255f && tint.g == ImmersiveStyle.Frame.g / 255f && tint.b == ImmersiveStyle.Frame.b / 255f,
                $"TP-9: the pictures' tint must be the frame's ink colour (got {tint.r}, {tint.g}, {tint.b}).");
        }

        // ------------------------------------------------------------------------------------------------------- TP-10

        private static void PictureHeight(Action<bool, string> assert)
        {
            // Every cell's drawn height follows VisorTipsTable.CapHeight: the ink 26 design px of it (the bumper's 18), the cell
            // 42 of it (the bumper's 34): 37.8 and 26.17, 61.07 and 49.44 at the right edge.
            bool inks = true, cells = true, pills = true, pillCells = true;
            var kinds = new HashSet<VisorTipCell>();
            foreach (VisorTipColumn column in new[] { Column(true, Kb12()), Column(true, Pad12()) })
            {
                for (int i = 0; i < column.Count; i++)
                {
                    ref readonly VisorTipPicture p = ref column.Row(i).Picture;
                    if (!column.Row(i).HasPicture)
                        continue;

                    kinds.Add(p.Cell);
                    ref readonly VisorTipQuad last = ref column.Quad(p.FirstQuad + p.QuadCount - 1);
                    float ink = p.InkBottom(p.InkRight) - p.InkTop(p.InkRight);
                    float cell = last.BottomAt(p.InkRight) - last.TopAt(p.InkRight);
                    if (p.Cell == VisorTipCell.Pill)
                    {
                        pills &= Near(ink, 26.17f, 0.05f);
                        pillCells &= Near(cell, 49.44f, 0.1f);
                    }
                    else
                    {
                        inks &= Near(ink, 37.8f, 0.05f);
                        cells &= Near(cell, 61.07f, 0.1f);
                    }
                }
            }

            assert(inks && pills, "TP-10: every picture's ink must be 37.8 tall at the right edge (the bumper 26.17), whichever cell it is.");
            assert(cells && pillCells, "TP-10: every cell must be 61.07 tall at the right edge (the bumper's 49.44), 8 design px of margin on both sides of its ink.");
            assert(kinds.Count == 12, $"TP-10: the sets must cover every picture kind but the white cell (covered {kinds.Count} of 12).");
        }

        // ------------------------------------------------------------------------------------------------------- TP-11

        private static void GroupAlpha(Action<bool, string> assert)
        {
            assert(VisorTipsTable.FollowsEntranceFade && VisorTipsTable.FollowsIdleFade,
                "TP-11: the column must follow both the overlay's entrance fade and its idle fade.");
            assert(Near(VisorTipColumn.Alpha(1f, 1f), 1f, 0.0001f) && Near(VisorTipColumn.Alpha(0.5f, 1f), 0.5f, 0.0001f)
                && Near(VisorTipColumn.Alpha(1f, 0.25f), 0.25f, 0.0001f) && Near(VisorTipColumn.Alpha(0.5f, 0.5f), 0.25f, 0.0001f),
                "TP-11: the group alpha must be the product of the entrance and idle fades.");

            try
            {
                HudOpacity.Store(0.5f);
                var awake = new ControlTipIdle();
                float opaque = VisorTipColumn.GroupAlpha(1f, 1f, 1f, awake);
                float dimmed = VisorTipColumn.GroupAlpha(1f, 0.6f, 0.5f, awake);
                float gated = VisorTipColumn.GroupAlpha(0.4f, 0.6f, 0.5f, awake);
                assert(Near(opaque, 0.5f, 0.0001f) && Near(dimmed, 0.15f, 0.0001f),
                    $"TP-11: at HUD opacity 0.5 the group alpha must take the opacity once, 0.5 at full fades and 0.15 at fades 0.6 and 0.5 (got {opaque} and {dimmed}; 1 and 0.3 is no opacity, 0.25 and 0.075 the opacity twice).");
                assert(Near(gated, 0.06f, 0.0001f),
                    $"TP-11: the ControlTips layer's alpha must multiply the group alpha: layer 0.4 at fades 0.6 and 0.5 and HUD opacity 0.5 gives 0.06 (got {gated}).");
            }
            finally
            {
                HudOpacity.Store(1f);
            }

            assert(Near(VisorTipColumn.Alpha(0.5f, 0.8f, false, true), 0.8f, 0.0001f) && Near(VisorTipColumn.Alpha(0.5f, 0.8f, true, false), 0.5f, 0.0001f)
                && Near(VisorTipColumn.Alpha(0.5f, 0.8f, false, false), 1f, 0.0001f),
                "TP-11: a fade whose switch is off must no longer dim the column.");

            ControlTipRow[] rows = Kb12();
            var column = new VisorTipColumn();
            Fill(column, true, rows);
            int version = column.Version;
            VisorTipColumn full = Column(true, rows);
            bool same = column.QuadCount == full.QuadCount && !Fill(column, true, rows) && column.Version == version;
            for (int i = 0; same && i < column.QuadCount; i++)
                same = SameQuad(column.Quad(i), full.Quad(i));
            assert(same, "TP-11: the group alpha must not enter the quads, the places or the changed test: the same rows at any alpha give the same quads and no change.");
        }

        // ------------------------------------------------------------------------------------------------------- TP-12

        private static void NoKey(Action<bool, string> assert)
        {
            ControlTipRow[] rows =
            {
                Tip("Cancel", string.Empty, "<Keyboard>/g", false),
                Tip("Wave", null, "<Keyboard>/g", false),
                Tip("Ping", "  ", "<Keyboard>/p", false),
                Tip("Fire", "LMB", "<Mouse>/leftButton", false),
            };
            VisorTipColumn column = Column(true, rows);
            string[] labels = { "CANCEL", "WAVE", "PING" };
            for (int i = 0; i < 3; i++)
            {
                ref readonly VisorTipRow row = ref column.Row(i);
                assert(row.Label.Text == labels[i] && !row.HasPicture && Near(row.Label.X, 2592.1f, 0.001f),
                    $"TP-12: {labels[i]}, a known path whose token shows nothing, must be its label alone ending at the edge 2592.1 (got {row.Label.Text} at {row.Label.X}, picture {row.HasPicture}).");
            }

            assert(column.Row(3).HasPicture && column.Count == 4 && column.QuadCount == 1,
                "TP-12: a row that does show a key must keep its picture beside rows that show none.");
        }

        // ------------------------------------------------------------------------------------------------------- TP-13

        private static void EmptyLabel(Action<bool, string> assert)
        {
            ControlTipRow[] rows =
            {
                Tip("Fire", "LMB", "<Mouse>/leftButton", false),
                Tip(string.Empty, "G", "<Keyboard>/g", false),
                Tip("Reload", "E", "<Keyboard>/e", false),
                Tip("   ", null, null, false),
                Tip(null, "  ", "<Keyboard>/q", false),
            };
            VisorTipColumn column = Column(true, rows);
            assert(column.Count == 3 && column.Row(0).Label.Text == "FIRE" && column.Row(2).Label.Text == "RELOAD",
                "TP-13: a row with neither a label nor a token (blank, empty or missing) must be no row at all.");
            assert(column.Row(0).FromBottom == 2 && column.Row(1).FromBottom == 1 && column.Row(2).FromBottom == 0
                && Near(VisorTipColumn.BaselineY(column.Row(0).FromBottom, 2300f), 1195.5f, 0.3f),
                "TP-13: the rows above a skipped row must close up: FIRE stands on the third row, y 1195.5 at x 2300, the picture-alone row on the second, RELOAD on the bottom.");

            ref readonly VisorTipRow alone = ref column.Row(1);
            assert(alone.HasPicture && alone.Picture.Text.Text == "G" && alone.Label.Text.Length == 0 && alone.LabelWidth == 0f
                && Near(alone.Picture.InkRight, 2592.1f, 0.001f),
                "TP-13: a row with a token and no label must be its picture alone at the right edge 2592.1, with no label text.");

            VisorTipColumn blanks = Column(true, new[] { Tip(string.Empty, null, "<Keyboard>/g", false), Tip(null, null, null, false), Tip(" ", " ", null, false) });
            assert(blanks.Count == 0 && blanks.QuadCount == 0, "TP-13: a set of rows with no label and no token must lay out nothing.");
        }

        // ------------------------------------------------------------------------------------------------------- TP-18

        private static void LongKeyNames(Action<bool, string> assert)
        {
            const float Limit = VisorTipsTable.KeyTextMaxWidth + VisorTipsTable.KeyPadding;
            foreach (string token in new[] { "LEFT/RIGHT", "Right Shift", "Right Control" })
            {
                VisorTipColumn whole = One("Switch", token, null, false);
                ref readonly VisorTipPicture cap = ref whole.Row(0).Picture;
                string expected = token.ToUpperInvariant();
                float natural = Width(expected, VisorTipsTable.Key) + VisorTipsTable.KeyPadding;
                assert(cap.Text.Text == expected && Near(cap.InkRight - cap.InkLeft, natural, 0.01f) && natural <= Limit + 0.01f,
                    $"TP-18: {expected} must not be cut and its cap must be {natural} wide, within the limit {Limit} (got '{cap.Text.Text}', {cap.InkRight - cap.InkLeft}).");
            }

            foreach (string token in new[] { "ABCDEFGHIJKLMN", "Hold Left Shift" })
            {
                VisorTipColumn column = One("Switch", token, null, false);
                ref readonly VisorTipPicture cap = ref column.Row(0).Picture;
                string shown = cap.Text.Text;
                assert(shown.EndsWith(Ellipsis, StringComparison.Ordinal) && Width(shown, VisorTipsTable.Key) <= VisorTipsTable.KeyTextMaxWidth,
                    $"TP-18: '{token}' must be cut with an ellipsis to at most {VisorTipsTable.KeyTextMaxWidth} px (got '{shown}').");
                assert(Near(cap.InkRight - cap.InkLeft, Limit, 0.01f),
                    $"TP-18: the cap of '{token}' must be exactly {Limit} wide (got {cap.InkRight - cap.InkLeft}).");
            }

            var rows = new ControlTipRow[12];
            for (int i = 0; i < rows.Length; i++)
                rows[i] = Tip(new string('x', 60), "Hold Left Shift", null, false);
            VisorTipColumn full = Column(true, rows);
            bool clear = true;
            for (int i = 0; i < full.Count; i++)
                clear &= full.Row(i).Label.X - full.Row(i).LabelWidth > HotbarEnd;
            bool has = full.Bounds(out float left, out _, out _, out _);
            assert(clear && has && left > HotbarEnd,
                $"TP-18: twelve rows of the longest label and the widest cap must keep every label's left end and the bounds right of the hotbar's end, x 1932 (bounds left {left}).");
        }

        // ------------------------------------------------------------------------------------------------------- TP-19

        private static void HoldMark(Action<bool, string> assert)
        {
            const string Suffix = " (HOLD)";
            VisorTipColumn plain = One("Turn safety off", "Q", "<Keyboard>/q", false);
            VisorTipColumn held = Held("Turn safety off", "Q", "<Keyboard>/q");
            ref readonly VisorTipRow p = ref plain.Row(0);
            ref readonly VisorTipRow h = ref held.Row(0);
            assert(h.Label.Text == "TURN SAFETY OFF" + Suffix && h.HasPicture && h.Picture.Cell == VisorTipCell.Keycap && h.Picture.Text.Text == "Q",
                $"TP-19: a hold row with a picture must read TURN SAFETY OFF (HOLD) beside its Q cap (got '{h.Label.Text}' with {Shown(in h)}).");
            assert(SamePicture(plain, held, 0) && h.Label.X == p.Label.X && h.Label.Y == p.Label.Y,
                $"TP-19: the hold mark must move neither the picture nor the label's right end: the Q cap's ink box, letter and quads and the label's anchor x {p.Label.X} must equal the row's without hold "
                + $"(got the anchor x {h.Label.X}, the ink {h.Picture.InkLeft} to {h.Picture.InkRight} against {p.Picture.InkLeft} to {p.Picture.InkRight}).");

            float added = Width("TURN SAFETY OFF" + Suffix, VisorTipsTable.Label) - Width("TURN SAFETY OFF", VisorTipsTable.Label);
            float shift = (p.Label.X - p.LabelWidth) - (h.Label.X - h.LabelWidth);
            assert(Near(shift, added, 0.01f) && Near(h.LabelWidth, Width(h.Label.Text, VisorTipsTable.Label), 0.001f),
                $"TP-19: the hold label's ink must start {added} further left, the width the suffix adds as measured (its own {Width(Suffix, VisorTipsTable.Label)} and one letter space), "
                + $"and its width must be the composed text's (moved {shift}, width {h.LabelWidth}).");

            bool plainCovered = plain.Bounds(out float plainLeft, out _, out float plainRight, out _);
            bool heldCovered = held.Bounds(out float heldLeft, out _, out float heldRight, out _);
            float heldInk = h.Label.X - h.LabelWidth;
            assert(plainCovered && heldCovered && Near(heldLeft, heldInk - 3f, 0.01f) && Near(plainLeft - heldLeft, added, 0.01f) && heldRight == plainRight,
                $"TP-19: the light's cover must grow to the hold label's left end {heldInk} less its 3 px margin, {added} left of the row's without hold, and keep its right end "
                + $"(got left {heldLeft} against {plainLeft}, right {heldRight} against {plainRight}).");

            VisorTipColumn bare = One(string.Empty, "G", "<Keyboard>/g", false);
            VisorTipColumn mark = Held(string.Empty, "G", "<Keyboard>/g");
            ref readonly VisorTipRow m = ref mark.Row(0);
            assert(m.Label.Text == "(HOLD)" && SamePicture(bare, mark, 0) && m.Picture.Text.Text == "G"
                && Near(m.Label.X, m.Picture.InkLeft - VisorTipsTable.LabelGap, 0.001f) && Near(m.LabelWidth, Width("(HOLD)", VisorTipsTable.Label), 0.001f),
                $"TP-19: a hold row with a token and no label must read (HOLD), {VisorTipsTable.LabelGap} left of its G cap, the cap where the row's without hold stands "
                + $"(got '{m.Label.Text}' ending at {m.Label.X}, {m.LabelWidth} wide, with {Shown(in m)}).");

            string sixty = new string('x', 60);
            string cut = Held(sixty, "G", "<Keyboard>/g").Row(0).Label.Text;
            float cutWidth = Width(cut, VisorTipsTable.Label);
            assert(cut == new string('X', 17) + Ellipsis + Suffix && cutWidth <= 314f && cutWidth > 314f - 12.545f,
                $"TP-19: a 60-character hold label must be cut to its longest start that fits 314 px with the ellipsis and the whole suffix after it, 17 X then '{Ellipsis}{Suffix}', 25 characters at 312.0 px "
                + $"(got '{cut}' at {cutWidth}).");

            const string Teleporter = "ACTIVATE THE TELEPORTER";
            string kept = One("Activate the teleporter", "G", "<Keyboard>/g", false).Row(0).Label.Text;
            string marked = Held("Activate the teleporter", "G", "<Keyboard>/g").Row(0).Label.Text;
            assert(kept == Teleporter && marked == "ACTIVATE THE TELE" + Ellipsis + Suffix && Width(marked, VisorTipsTable.Label) <= 314f,
                $"TP-19: {Teleporter}, {Width(Teleporter, VisorTipsTable.Label)} px, fits 314 px alone but not with the suffix ({Width(Teleporter + Suffix, VisorTipsTable.Label)} px), "
                + $"so it must stay whole without hold and be cut to ACTIVATE THE TELE{Ellipsis}{Suffix} with it (got '{kept}' and '{marked}' at {Width(marked, VisorTipsTable.Label)}).");

            // A hold row whose key shows nothing (no token, an empty one or a blank one, whatever the path) is its label alone,
            // marked by the same rule as a row beside a picture.
            VisorTipColumn labelOnly = One("Turn safety off", null, null, false);
            ref readonly VisorTipRow l = ref labelOnly.Row(0);
            foreach (string token in new[] { null, string.Empty, "  " })
            {
                VisorTipColumn keyless = Held("Turn safety off", token, "<Keyboard>/q");
                ref readonly VisorTipRow k = ref keyless.Row(0);
                assert(k.Label.Text == "TURN SAFETY OFF" + Suffix && !k.HasPicture && keyless.QuadCount == 0 && k.Label.X == l.Label.X && k.Label.Y == l.Label.Y
                    && Near(k.LabelWidth, Width(k.Label.Text, VisorTipsTable.Label), 0.001f),
                    $"TP-19: a hold row whose key shows nothing ({(token == null ? "no token" : $"token '{token}'")}) must read TURN SAFETY OFF (HOLD) with no picture, right-aligned where the label-only row without hold ends, x {l.Label.X} "
                    + $"(got '{k.Label.Text}' ending at {k.Label.X}, {k.LabelWidth} wide, with {Shown(in k)}).");
            }

            VisorTipColumn keylessHeld = Held("Turn safety off", null, null);
            bool labelCovered = labelOnly.Bounds(out float labelLeft, out _, out float labelRight, out _);
            bool keylessCovered = keylessHeld.Bounds(out float keylessLeft, out _, out float keylessRight, out _);
            float keylessInk = keylessHeld.Row(0).Label.X - keylessHeld.Row(0).LabelWidth;
            assert(labelCovered && keylessCovered && Near(keylessLeft, keylessInk - 3f, 0.01f) && Near(labelLeft - keylessLeft, added, 0.01f) && keylessRight == labelRight,
                $"TP-19: a hold row with no picture must grow the light's cover to its label's left end {keylessInk} less its 3 px margin, {added} left of the label-only row's without hold, and keep its right end "
                + $"(got left {keylessLeft} against {labelLeft}, right {keylessRight} against {labelRight}).");

            string keylessCut = Held(sixty, null, null).Row(0).Label.Text;
            string keylessKept = One("Activate the teleporter", null, null, false).Row(0).Label.Text;
            string keylessMarked = Held("Activate the teleporter", null, null).Row(0).Label.Text;
            assert(keylessCut == cut && keylessKept == Teleporter && keylessMarked == marked,
                $"TP-19: a hold row with no picture must cut its label by the same 314 px rule with the suffix whole: '{cut}' for 60 characters, and {Teleporter} whole without hold but '{marked}' with it "
                + $"(got '{keylessCut}', '{keylessKept}' and '{keylessMarked}').");

            string plainKeyed = Column(false, new[] { Tip("Reload", "E", "<Keyboard>/e", false, true) }).Row(0).Label.Text;
            string plainKeyless = Column(false, new[] { Tip("Reload", null, null, false, true) }).Row(0).Label.Text;
            assert(plainKeyed == "RELOAD : [E]" + Suffix && plainKeyless == "RELOAD",
                $"TP-19: without the sheet a hold row must keep its line as before, RELOAD : [E] (HOLD) with one mark, and RELOAD for a row with no token "
                + $"(got '{plainKeyed}' and '{plainKeyless}').");

            var column = new VisorTipColumn();
            ControlTipRow[] rows = Kb4();
            Fill(column, true, rows);
            int version = column.Version;
            ControlTipRow[] holding = Kb4();
            holding[3] = Tip("Turn safety off", "Q", "<Keyboard>/q", false, true);
            bool on = Fill(column, true, holding);
            string onText = column.Row(3).Label.Text;
            long before = GC.GetAllocatedBytesForCurrentThread();
            bool again = Fill(column, true, holding);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            bool off = Fill(column, true, rows);
            string offText = column.Row(3).Label.Text;
            assert(on && onText == "TURN SAFETY OFF" + Suffix && off && offText == "TURN SAFETY OFF" && column.Version == version + 2,
                $"TP-19: flipping only the hold flag between two sets must count as a change each way and lay the row out again with and without (HOLD) "
                + $"(got {on} '{onText}', then {off} '{offText}', version {column.Version} from {version}).");
            assert(!again && allocated == 0,
                $"TP-19: the same hold set given again must report no change and allocate nothing (changed {again}, allocated {allocated} bytes).");

            var widest = new ControlTipRow[12];
            for (int i = 0; i < widest.Length; i++)
                widest[i] = Tip(sixty, "Hold Left Shift", null, false, true);
            VisorTipColumn full = Column(true, widest);
            bool clear = true, suffixed = true;
            for (int i = 0; i < full.Count; i++)
            {
                clear &= full.Row(i).Label.X - full.Row(i).LabelWidth > HotbarEnd;
                suffixed &= full.Row(i).Label.Text.EndsWith(Ellipsis + Suffix, StringComparison.Ordinal);
            }
            bool has = full.Bounds(out float left, out _, out _, out _);
            assert(full.Count == 12 && clear && suffixed && has && left > HotbarEnd,
                $"TP-19: twelve hold rows of the longest label and the widest cap must each end in '{Ellipsis}{Suffix}' and keep every label's left end and the bounds right of the hotbar's end, x 1932 "
                + $"(rows {full.Count}, suffixed {suffixed}, bounds left {left}).");
        }

        // ------------------------------------------------------------------------------------------------------- TP-14

        private static void EmptyAndBounds(Action<bool, string> assert)
        {
            VisorTipColumn column = Column(true, Kb4());
            assert(!column.Set(Kb4(), 0, 4, Mono, Ellipsis, true) && column.Count == 4, "TP-14: the four-row set must stay four rows.");
            assert(column.Set(Kb4(), 0, 0, Mono, Ellipsis, true), "TP-14: taking the rows away must report a change.");
            bool has = column.Bounds(out float l, out float t, out float r, out float b);
            assert(column.Count == 0 && column.QuadCount == 0 && !has && l == 0f && t == 0f && r == 0f && b == 0f,
                "TP-14: a set of no rows must lay out no label and no quad and have empty bounds.");

            VisorTipColumn fresh = Column(true, Array.Empty<ControlTipRow>());
            assert(!fresh.Bounds(out _, out _, out _, out _), "TP-14: a column that never had a row must have empty bounds.");

            VisorTipColumn kb = Column(true, Kb4());
            bool covered = kb.Bounds(out float left, out float top, out float right, out float bottom);
            // The ink the picture measures: TURN SAFETY OFF's label box starts at x 2362.2 and the bottom Q cap's bottom is y 1336.5
            // at its centre and falls 0.1427 a px towards its right end; the cover adds 3 px on every side. The top is the top
            // row's label, whose cap top at its left end stands above its picture's.
            assert(covered && Near(left, 2362.2f - 3f, 0.5f), $"TP-14: the bounds must start 3 px left of the widest label, x 2359.2 (got {left}).");
            assert(covered && Near(right, 2592.1f + 3f, 0.01f), $"TP-14: the bounds must end 3 px right of the pictures, x 2595.1 (got {right}).");
            assert(covered && Near(top, 1176.5f - 0.3f - 0.1080f * (2546.0f - 2401.2f) - 12.70f - 3f, 0.5f),
                $"TP-14: the bounds must start 3 px above the top row's label cap, y 1144.9: its baseline 1176.5 at the ink end x 2546.0 less the 0.3 dilation, falling 0.108 a px to the ink start x 2401.2, less the 12.70 cap (got {top}).");
            assert(covered && Near(bottom, 1336.5f + 0.1427f * 14.1f + 3f, 0.5f), $"TP-14: the bounds must end 3 px below the bottom row's picture, y 1341.5 (got {bottom}).");

            VisorTipColumn two = Column(true, new[] { Kb4()[0], Kb4()[3] });
            two.Bounds(out _, out float twoTop, out _, out _);
            assert(twoTop > top + 90f, $"TP-14: bounds must cover only the rows that are up: two rows must start lower than four (got {twoTop} against {top}).");
        }

        // ------------------------------------------------------------------------------------------------------- TP-15

        private static void BottomIsLast(Action<bool, string> assert)
        {
            var column = new VisorTipColumn();
            Fill(column, true, Kb4());
            ref readonly VisorTipRow oldBottom = ref column.Row(3);
            assert(oldBottom.Label.Text == "TURN SAFETY OFF" && oldBottom.FromBottom == 0 && Near(VisorTipColumn.BaselineY(0, 2592f), 1329.3f, 0.3f),
                "TP-15: in the four-row set TURN SAFETY OFF, the last line, must be the bottom row, y 1329.3 at x 2592.");

            ControlTipRow[] five = Append(Kb4(), Tip("Ping", "MMB", "<Mouse>/middleButton", false));
            assert(Fill(column, true, five) && column.Count == 5, "TP-15: a line appended to the set must report a change and make five rows.");
            ref readonly VisorTipRow moved = ref column.Row(3);
            ref readonly VisorTipRow added = ref column.Row(4);
            ref readonly VisorTipRow top = ref column.Row(0);
            assert(moved.Label.Text == "TURN SAFETY OFF" && moved.FromBottom == 1 && Near(VisorTipColumn.BaselineY(moved.FromBottom, 2592f), 1279.8f, 0.3f),
                "TP-15: with one line appended the old bottom row must be the second row, k = 1, y 1279.8 at x 2592.");
            assert(added.Label.Text == "PING" && added.FromBottom == 0 && Near(VisorTipColumn.BaselineY(added.FromBottom, 2592f), 1329.3f, 0.3f),
                "TP-15: the appended line must be the new bottom row, y 1329.3 at x 2592.");
            assert(top.Label.Text == "DROP SHOTGUN" && top.FromBottom == 4 && Near(VisorTipColumn.BaselineY(top.FromBottom, 2592f), 1131.5f, 0.3f),
                "TP-15: every earlier row must move up one: DROP SHOTGUN from the fourth row to the fifth, y 1131.5 at x 2592.");
        }

        // ------------------------------------------------------------------------------------------------------- TP-16

        private static void StartIndex(Action<bool, string> assert)
        {
            ControlTipRow[] withCursor = Prepend(Tip("Pick up", "F", "<Keyboard>/f", false), Kb4());
            var skipped = new VisorTipColumn();
            skipped.Set(withCursor, 1, 4, Mono, Ellipsis, true);
            VisorTipColumn plain = Column(true, Kb4());
            bool same = skipped.Count == 4 && skipped.Row(0).Label.Text == "DROP SHOTGUN" && skipped.QuadCount == plain.QuadCount;
            for (int i = 0; same && i < skipped.QuadCount; i++)
                same = SameQuad(skipped.Quad(i), plain.Quad(i));
            assert(same, "TP-16: rows taken from start 1 must lay out as the same rows alone: the first row is skipped and the rest keep their places.");

            assert(skipped.Set(withCursor, 0, 5, Mono, Ellipsis, true) && skipped.Count == 5 && skipped.Row(0).Label.Text == "PICK UP",
                "TP-16: rows taken from start 0 must include the first row.");
            skipped.Set(withCursor, 3, 99, Mono, Ellipsis, true);
            assert(skipped.Count == 2 && skipped.Row(0).Label.Text == "RELOAD", "TP-16: a count past the array's end must stop at the end.");
            skipped.Set(withCursor, 9, 3, Mono, Ellipsis, true);
            assert(skipped.Count == 0, "TP-16: a start past the array's end must give no rows.");
            assert(!skipped.Set(null, 0, 3, Mono, Ellipsis, true) && skipped.Count == 0, "TP-16: no array must give no rows.");
        }

        // ------------------------------------------------------------------------------------------------------- TP-17

        private static void ChangedTest(Action<bool, string> assert)
        {
            ControlTipRow[] baseline = Kb4();
            assert(!Differs(Kb4()), "TP-17: equal rows must not differ.");

            ControlTipRow[] label = Kb4();
            label[1] = Tip("Shoot", "LMB", "<Mouse>/leftButton", false);
            assert(Differs(label), "TP-17: a changed stripped label must differ.");

            ControlTipRow[] token = Kb4();
            token[2] = Tip("Reload", "R", "<Keyboard>/e", false);
            assert(Differs(token), "TP-17: a changed token must differ.");

            ControlTipRow[] path = Kb4();
            path[2] = Tip("Reload", "E", "<Keyboard>/r", false);
            assert(Differs(path), "TP-17: a changed path must differ.");

            ControlTipRow[] hold = Kb4();
            hold[2] = Tip("Reload", "E", "<Keyboard>/e", false, true);
            assert(Differs(hold), "TP-17: a changed hold flag must differ.");

            ControlTipRow[] pad = Kb4();
            pad[2] = Tip("Reload", "E", "<Keyboard>/e", true);
            assert(Differs(pad), "TP-17: a changed pad flag must differ.");

            assert(Differs(baseline, 0, 3), "TP-17: a changed count must differ.");
            assert(Differs(baseline, 0, 4, false), "TP-17: a changed no-sheet flag must differ.");
            assert(Differs(baseline, 0, 4, true, "..."), "TP-17: a changed ellipsis must differ.");
            ControlTipRow[] cursor = Kb4();
            cursor[2] = cursor[2].AsCursor();
            assert(!Differs(cursor), "TP-17: the cursor flag must not enter the changed test.");
        }

        private static bool Differs(ControlTipRow[] rows, int start = 0, int count = -1, bool sheet = true, string ellipsis = Ellipsis)
        {
            var column = new VisorTipColumn();
            Fill(column, true, Kb4());
            return column.Set(rows, start, count < 0 ? rows.Length : count, Mono, ellipsis, sheet);
        }

        // ------------------------------------------------------------------------------------------------------- TP-20

        private const float IdleFrame = 0.125f;

        // The Idle Fade "Control tips" row on the column through what the attachment runs: ControlTipIdle.Step once a frame
        // beside the overlay's quiet time, then VisorTipColumn.GroupAlpha, in frames of 1/8 s. The defaults (Delay 4,
        // Resting Opacity 0.3, Fade 0.5) and one other set (1.5, 0.5, 2).
        private static void IdleFadeRow(Action<bool, string> assert)
        {
            using var settings = new IdleFadeScope();
            try
            {
                foreach (HudIdleMode mode in new[] { HudIdleMode.Follow, HudIdleMode.Never, HudIdleMode.Fade, HudIdleMode.Hide })
                {
                    settings.Set(false, mode, 4f, 0.3f, 0.5f);
                    ControlTipIdle off = Quiet(48);
                    assert(ControlTipIdle.Mode == HudIdleMode.Never && Today(off),
                        $"TP-20: with Fade HUD when idle off, Control tips {mode} must leave the column at today's alpha, the layer times the HUD opacity of the two fades' product, after 6 s of quiet (got {AlphaAt(off)}).");
                }

                foreach (HudIdleMode mode in new[] { HudIdleMode.Follow, HudIdleMode.Fade })
                {
                    settings.Set(true, mode, 4f, 0.3f, 0.5f);
                    float quiet = 0f;
                    var row = new ControlTipIdle();
                    Idle(row, ref quiet, 31);
                    float before = AlphaAt(row);
                    Idle(row, ref quiet, 3);
                    float mid = AlphaAt(row);
                    Idle(row, ref quiet, 2);
                    float rest = AlphaAt(row);
                    assert(before == 1f && Near(mid, 0.65f, 1e-5f) && rest == 0.3f,
                        $"TP-20: Control tips {mode} with the defaults (Delay 4, Resting Opacity 0.3, Fade 0.5) must keep the column at 1 through 3.875 s of quiet, blend it to 0.65 halfway through the fade at 4.25 s and rest it at 0.3 from 4.5 s (got {before}, {mid}, {rest}).");
                }

                settings.Set(true, HudIdleMode.Never, 4f, 0.3f, 0.5f);
                ControlTipIdle vanilla = Quiet(48);
                assert(ControlTipIdle.Mode == HudIdleMode.Never && Today(vanilla),
                    $"TP-20: Control tips Vanilla (Never) with Fade HUD when idle on must leave the column at today's alpha after 6 s of quiet (got {AlphaAt(vanilla)}).");

                settings.Set(true, HudIdleMode.Hide, 4f, 0.3f, 0.5f);
                ControlTipIdle halfHidden = Quiet(34);
                ControlTipIdle hidden = Quiet(36);
                assert(Near(AlphaAt(halfHidden), 0.5f, 1e-6f) && AlphaAt(hidden) == 0f,
                    $"TP-20: Control tips Hide must blend the column to 0.5 halfway through the fade at 4.25 s and hide it, alpha 0, from 4.5 s (got {AlphaAt(halfHidden)}, {AlphaAt(hidden)}).");

                ControlTipsVisibility.Mode.Value = ControlTipsMode.Always;
                ControlTipIdle pinned = Quiet(48);
                assert(ControlTipIdle.Mode == HudIdleMode.Never && Today(pinned),
                    $"TP-20: [Elements] Control Tips = Always must keep the column from fading under Control tips Hide: the row resolves to Never and the column shows today's alpha after 6 s of quiet (mode {ControlTipIdle.Mode}, got {AlphaAt(pinned)}).");
                ControlTipsVisibility.Mode.Value = ControlTipsMode.Vanilla;

                settings.Set(true, HudIdleMode.Follow, 4f, 0.3f, 0.5f);
                {
                    float quiet = 0f;
                    var row = new ControlTipIdle();
                    Idle(row, ref quiet, 36);
                    quiet = 0f;
                    Idle(row, ref quiet, 1);
                    float waking = AlphaAt(row);
                    Idle(row, ref quiet, 3);
                    float awake = AlphaAt(row);
                    Idle(row, ref quiet, 27);
                    float held = AlphaAt(row);
                    Idle(row, ref quiet, 5);
                    float again = AlphaAt(row);
                    assert(Near(waking, 0.475f, 1e-5f) && awake == 1f && held == 1f && again == 0.3f,
                        $"TP-20: the overlay's activity must start the column's quiet time over and wake it as the stock tips wake, by 1 / Fade Seconds: from rest 0.475 an eighth of a second later, 1 after 0.5 s, still 1 at 3.875 s and at rest 0.3 again at 4.5 s (got {waking}, {awake}, {held}, {again}).");

                    row.Wake();
                    Idle(row, ref quiet, 4);
                    float woken = AlphaAt(row);
                    Idle(row, ref quiet, 27);
                    float stays = AlphaAt(row);
                    Idle(row, ref quiet, 5);
                    float rests = AlphaAt(row);
                    assert(woken == 1f && stays == 1f && rests == 0.3f,
                        $"TP-20: a change of the column's own rows must wake it the same way while the overlay stays quiet: 1 after 0.5 s, still 1 at 3.875 s, at rest 0.3 at 4.5 s (got {woken}, {stays}, {rests}).");

                    HudOpacity.Store(0.5f);
                    float dimmed = AlphaAt(row);
                    HudOpacity.Store(1f);
                    assert(Near(dimmed, 0.15f, 1e-6f),
                        $"TP-20: at HUD opacity 0.5 a column at rest 0.3 must show 0.15, the opacity taken once (got {dimmed}; 0.3 is no opacity, 0.075 the opacity twice).");

                    float low = VisorTipColumn.GroupAlpha(1f, 1f, 0.2f, row);
                    assert(low == 0.2f,
                        $"TP-20: a column the overlay shows at 0.2, below Resting Opacity 0.3, must stay at 0.2 at rest, never raised to the rest (got {low}).");
                }

                foreach ((string what, float layer, int rows) in new[] { ("hidden ControlTips layer", 0f, 4), ("column with no rows", 1f, 0) })
                {
                    float quiet = 0f;
                    var row = new ControlTipIdle();
                    Idle(row, ref quiet, 36);
                    Idle(row, ref quiet, 1, layer, rows);
                    float cleared = row.Weight;
                    Idle(row, ref quiet, 31);
                    float held = AlphaAt(row);
                    Idle(row, ref quiet, 5);
                    float again = AlphaAt(row);
                    assert(cleared == 0f && held == 1f && again == 0.3f,
                        $"TP-20: a {what} must clear the column's quiet time and wake it at once, so shown again it stays at 1 through 3.875 s and rests at 0.3 at 4.5 s (got weight {cleared}, then {held}, {again}).");
                }

                settings.Set(true, HudIdleMode.Fade, 1.5f, 0.5f, 2f);
                {
                    float quiet = 0f;
                    var row = new ControlTipIdle();
                    Idle(row, ref quiet, 11);
                    float before = AlphaAt(row);
                    Idle(row, ref quiet, 9);
                    float mid = AlphaAt(row);
                    Idle(row, ref quiet, 8);
                    float rest = AlphaAt(row);
                    assert(before == 1f && Near(mid, 0.75f, 1e-6f) && rest == 0.5f,
                        $"TP-20: Control tips Fade with Delay 1.5, Resting Opacity 0.5 and Fade 2 must keep the column at 1 through 1.375 s of quiet, blend it to 0.75 at 2.5 s and rest it at 0.5 from 3.5 s (got {before}, {mid}, {rest}).");
                }
                settings.Set(true, HudIdleMode.Hide, 1.5f, 0.5f, 2f);
                ControlTipIdle gone = Quiet(28);
                assert(AlphaAt(gone) == 0f,
                    $"TP-20: Control tips Hide with Delay 1.5 and Fade 2 must hide the column, alpha 0, from 3.5 s of quiet (got {AlphaAt(gone)}).");
            }
            finally
            {
                HudOpacity.Store(1f);
            }
        }

        // IdleFadeScope leaves both settings classes as it found them. Bound, as the rows before this one leave them: the
        // same binding, values, save flags and transition seconds. Unbound, as in a process where no row bound them yet
        // (made here by emptying the process's binding for the check and putting it back after): unbound again.
        private static void ScopeLeavesSettings(Action<bool, string> assert)
        {
            float transition = HudTransitionFade.Seconds;
            var idle = new SettingsBinding(typeof(HudIdleFadeSettings));
            var tips = new SettingsBinding(typeof(ControlTipsVisibility));
            ChangeInScope();
            var idleAfter = new SettingsBinding(typeof(HudIdleFadeSettings));
            var tipsAfter = new SettingsBinding(typeof(ControlTipsVisibility));
            float transitionAfter = HudTransitionFade.Seconds;
            bool kept = idle.Same(idleAfter) && tips.Same(tipsAfter) && idleAfter.Text == idle.Text && tipsAfter.Text == tips.Text
                && transitionAfter == transition;

            idle.Clear();
            tips.Clear();
            string left;
            bool unbound;
            try
            {
                ChangeInScope();
                var idleLeft = new SettingsBinding(typeof(HudIdleFadeSettings));
                var tipsLeft = new SettingsBinding(typeof(ControlTipsVisibility));
                left = $"{idleLeft.Text}; {tipsLeft.Text}; transition {HudTransitionFade.Seconds}";
                unbound = !idleLeft.Bound && !tipsLeft.Bound && HudIdleFadeSettings.Enabled == null && ControlTipsVisibility.Mode == null
                    && HudTransitionFade.Seconds == transition;
            }
            finally
            {
                idle.Restore();
                tips.Restore();
                HudTransitionFade.Seconds = transition;
            }

            assert(kept && unbound,
                $"TP-20: IdleFadeScope must leave the Idle Fade keys and [Elements] Control Tips as it found them: bound, the same binding with the same values, save flags and transition seconds {transition} "
                + $"({idle.Text}; {tips.Text}), and unbound where no row had bound them, with the same transition seconds "
                + $"(got {idleAfter.Text}; {tipsAfter.Text}; transition {transitionAfter}; unbound case {left}).");
        }

        // A scope that writes every key it covers, then ends.
        private static void ChangeInScope()
        {
            using var scope = new IdleFadeScope();
            scope.Set(true, HudIdleMode.Hide, 1.5f, 0.5f, 2f);
            ControlTipsVisibility.Mode.Value = ControlTipsMode.Always;
        }

        // A new column's Idle Fade row after <frames> quiet frames.
        private static ControlTipIdle Quiet(int frames)
        {
            float quiet = 0f;
            var row = new ControlTipIdle();
            Idle(row, ref quiet, frames);
            return row;
        }

        // <frames> frames of 1/8 s with no activity, the overlay's quiet time running on beside the column's.
        private static void Idle(ControlTipIdle row, ref float quiet, int frames, float layer = 1f, int rows = 4)
        {
            for (int i = 0; i < frames; i++)
            {
                quiet += IdleFrame;
                row.Step(IdleFrame, quiet, layer, rows);
            }
        }

        // The column's alpha at layer 1 and both fades 1.
        private static float AlphaAt(ControlTipIdle row) => VisorTipColumn.GroupAlpha(1f, 1f, 1f, row);

        // The column at today's alpha, bit for bit: the layer times the HUD opacity of the two fades' product.
        private static bool Today(ControlTipIdle row)
        {
            bool same = true;
            foreach ((float layer, float entrance, float idle) in new[] { (1f, 1f, 1f), (1f, 0.6f, 0.5f), (0.4f, 1f, 0.2f) })
                same &= BitConverter.SingleToInt32Bits(VisorTipColumn.GroupAlpha(layer, entrance, idle, row))
                    == BitConverter.SingleToInt32Bits(layer * HudOpacity.Apply(VisorTipColumn.Alpha(entrance, idle)));
            return same;
        }

        // ----------------------------------------------------------------------------------------------------- the sets

        // One tip row; the cursor flag the replay's rows may carry is not read by the model.
        private static ControlTipRow Tip(string label, string token, string path, bool pad, bool hold = false) =>
            new ControlTipRow(label, token, path, hold, pad, false);

        // The X7 sample sets, top line first.
        private static ControlTipRow[] Kb12() => new[]
        {
            Tip("Drop shotgun", "G", "<Keyboard>/g", false), Tip("Fire", "LMB", "<Mouse>/leftButton", false),
            Tip("Reload", "E", "<Keyboard>/e", false), Tip("Turn safety off", "Q", "<Keyboard>/q", false),
            Tip("Scan", "RMB", "<Mouse>/rightButton", false), Tip("Emote wheel", "`", "<Keyboard>/backquote", false),
            Tip("Player menu", "P", "<Keyboard>/p", false), Tip("Push to talk", "T", "<Keyboard>/t", false),
            Tip("Ping", "MMB", "<Mouse>/middleButton", false), Tip("Rotate", "R", "<Keyboard>/r", false),
            Tip("Cancel", "Mouse 4", "<Mouse>/backButton", false), Tip("Place item", "F", "<Keyboard>/f", false),
        };

        private static ControlTipRow[] Pad12() => new[]
        {
            Tip("Drop shotgun", "B", "<Gamepad>/buttonEast", true), Tip("Fire", "RT", "<Gamepad>/rightTrigger", true),
            Tip("Reload", "Up", "<Gamepad>/dpad/up", true), Tip("Turn safety off", "Down", "<Gamepad>/dpad/down", true),
            Tip("Scan", "LT", "<Gamepad>/leftTrigger", true), Tip("Emote wheel", "RS", "<Gamepad>/rightStick", true),
            Tip("Player menu", "LB", "<Gamepad>/leftShoulder", true), Tip("Push to talk", "Y", "<Gamepad>/buttonNorth", true),
            Tip("Ping", "Left", "<Gamepad>/dpad/left", true), Tip("Rotate", "Right", "<Gamepad>/dpad/right", true),
            Tip("Cancel", "Button 9", "<Gamepad>/start", true), Tip("Place item", "X", "<Gamepad>/buttonWest", true),
        };

        private static ControlTipRow[] Kb4() => new[]
        {
            Tip("Drop shotgun", "G", "<Keyboard>/g", false), Tip("Fire", "LMB", "<Mouse>/leftButton", false),
            Tip("Reload", "E", "<Keyboard>/e", false), Tip("Turn safety off", "Q", "<Keyboard>/q", false),
        };

        private static ControlTipRow[] Pad4() => new[]
        {
            Tip("Drop shotgun", "B", "<Gamepad>/buttonEast", true), Tip("Fire", "RT", "<Gamepad>/rightTrigger", true),
            Tip("Reload", "Up", "<Gamepad>/dpad/up", true), Tip("Turn safety off", "Down", "<Gamepad>/dpad/down", true),
        };

        private static ControlTipRow[] Append(ControlTipRow[] rows, ControlTipRow extra)
        {
            var longer = new ControlTipRow[rows.Length + 1];
            Array.Copy(rows, longer, rows.Length);
            longer[rows.Length] = extra;
            return longer;
        }

        private static ControlTipRow[] Prepend(ControlTipRow extra, ControlTipRow[] rows)
        {
            var longer = new ControlTipRow[rows.Length + 1];
            longer[0] = extra;
            Array.Copy(rows, 0, longer, 1, rows.Length);
            return longer;
        }

        // ------------------------------------------------------------------------------------------------------- helpers

        private static bool Fill(VisorTipColumn column, bool sheet, ControlTipRow[] rows) =>
            column.Set(rows, 0, rows.Length, Mono, Ellipsis, sheet);

        private static VisorTipColumn Column(bool sheet, ControlTipRow[] rows)
        {
            var column = new VisorTipColumn();
            Fill(column, sheet, rows);
            return column;
        }

        private static VisorTipColumn One(string label, string token, string path, bool pad) =>
            Column(true, new[] { Tip(label, token, path, pad) });

        private static VisorTipColumn Held(string label, string token, string path) =>
            Column(true, new[] { Tip(label, token, path, false, true) });

        // The lines LINE 0 ... with no token: labels alone, ending at the right edge.
        private static VisorTipColumn Plain(int count)
        {
            var rows = new ControlTipRow[count];
            for (int i = 0; i < count; i++)
                rows[i] = Tip("Line " + i, null, null, false);
            return Column(true, rows);
        }

        private static float InkWidth(string label, string token, string path, bool pad)
        {
            VisorTipColumn column = One(label.Length == 0 ? "x" : label, token, path, pad);
            ref readonly VisorTipPicture picture = ref column.Row(0).Picture;
            return picture.InkRight - picture.InkLeft;
        }

        private static bool SameQuad(in VisorTipQuad a, in VisorTipQuad b) =>
            a.X0 == b.X0 && a.X1 == b.X1 && a.TopY0 == b.TopY0 && a.BottomY0 == b.BottomY0 && a.TopY1 == b.TopY1 && a.BottomY1 == b.BottomY1
            && a.U0 == b.U0 && a.V0 == b.V0 && a.U1 == b.U1 && a.V1 == b.V1;

        // Row <row>'s picture in both columns: the same cell, ink box, text and quads.
        private static bool SamePicture(VisorTipColumn a, VisorTipColumn b, int row)
        {
            ref readonly VisorTipPicture p = ref a.Row(row).Picture;
            ref readonly VisorTipPicture q = ref b.Row(row).Picture;
            bool same = a.Row(row).HasPicture && b.Row(row).HasPicture && p.Cell == q.Cell && p.InkLeft == q.InkLeft && p.InkRight == q.InkRight
                && p.InkTopLeft == q.InkTopLeft && p.InkBottomLeft == q.InkBottomLeft && p.InkTopRight == q.InkTopRight
                && p.InkBottomRight == q.InkBottomRight && p.Text.Text == q.Text.Text && p.Text.X == q.Text.X && p.Text.Y == q.Text.Y
                && p.QuadCount == q.QuadCount;
            for (int i = 0; same && i < p.QuadCount; i++)
                same = SameQuad(a.Quad(p.FirstQuad + i), b.Quad(q.FirstQuad + i));
            return same;
        }

        // What a row's picture shows, for a failure message: its cell and text, or no picture.
        internal static string Shown(in VisorTipRow row) =>
            row.HasPicture ? row.Picture.Cell + " " + (row.Picture.Text.Text ?? "(no text)") : "no picture";

        private static float Width(string text, in VisorText style) =>
            text.Length * 10.918f * style.Cap / 12.70f + style.Spacing * Math.Max(0, text.Length - 1);

        private static bool Near(float a, float b, float tolerance) => Math.Abs(a - b) <= tolerance;

        /// <summary>
        /// The Idle Fade keys and <c>[Elements] Control Tips</c> for rows that set them: bound to a scratch config when no
        /// earlier row bound them, written without saving. Dispose puts back the values, the save flags, Core's transition
        /// seconds and the binding itself, so a settings class the scope bound reads as unbound again and a later row's
        /// <c>BindConfig</c> binds its own config.
        /// </summary>
        internal sealed class IdleFadeScope : IDisposable
        {
            private readonly SettingsBinding _idleBinding = new SettingsBinding(typeof(HudIdleFadeSettings));
            private readonly SettingsBinding _tipsBinding = new SettingsBinding(typeof(ControlTipsVisibility));
            private readonly float _transition = HudTransitionFade.Seconds;
            private readonly ConfigFile _idleConfig;
            private readonly ConfigFile _tipsConfig;
            private readonly bool _idleSaves;
            private readonly bool _tipsSaves;
            private readonly bool _enabled;
            private readonly HudIdleMode _mode;
            private readonly float _delay;
            private readonly float _rest;
            private readonly float _fade;
            private readonly ControlTipsMode _visibility;

            internal IdleFadeScope()
            {
                if (HudIdleFadeSettings.Enabled == null)
                    HudIdleFadeSettings.BindConfig(Scratch());
                if (ControlTipsVisibility.Mode == null)
                    ControlTipsVisibility.BindConfig(Scratch());
                _idleConfig = HudIdleFadeSettings.Enabled.ConfigFile;
                _tipsConfig = ControlTipsVisibility.Mode.ConfigFile;
                _idleSaves = _idleConfig.SaveOnConfigSet;
                _tipsSaves = _tipsConfig.SaveOnConfigSet;
                _idleConfig.SaveOnConfigSet = false;
                _tipsConfig.SaveOnConfigSet = false;
                _enabled = HudIdleFadeSettings.Enabled.Value;
                _mode = HudIdleFadeSettings.ControlTips.Value;
                _delay = HudIdleFadeSettings.DelaySeconds.Value;
                _rest = HudIdleFadeSettings.RestingOpacity.Value;
                _fade = HudIdleFadeSettings.FadeSeconds.Value;
                _visibility = ControlTipsVisibility.Mode.Value;
            }

            /// <summary>The master, the Control tips row and the timing, all at once.</summary>
            internal void Set(bool master, HudIdleMode mode, float delay, float rest, float fade)
            {
                HudIdleFadeSettings.Enabled.Value = master;
                HudIdleFadeSettings.ControlTips.Value = mode;
                HudIdleFadeSettings.DelaySeconds.Value = delay;
                HudIdleFadeSettings.RestingOpacity.Value = rest;
                HudIdleFadeSettings.FadeSeconds.Value = fade;
            }

            public void Dispose()
            {
                Set(_enabled, _mode, _delay, _rest, _fade);
                ControlTipsVisibility.Mode.Value = _visibility;
                _tipsConfig.SaveOnConfigSet = _tipsSaves;
                _idleConfig.SaveOnConfigSet = _idleSaves;
                _tipsBinding.Restore();
                _idleBinding.Restore();
                HudTransitionFade.Seconds = _transition;
            }

            private static ConfigFile Scratch() =>
                new ConfigFile(Path.Combine(Path.GetTempPath(), "VisorTipRows-" + Guid.NewGuid().ToString("N") + ".cfg"), false)
                {
                    SaveOnConfigSet = false,
                };
        }

        /// <summary>
        /// A settings class's binding as the process holds it: its <see cref="ConfigFile"/> and every entry in its static
        /// fields (the entry properties' backing fields among them), which its <c>BindConfig</c> fills once and the plugin
        /// never clears. <see cref="Text"/> is their values when taken.
        /// </summary>
        private sealed class SettingsBinding
        {
            private readonly FieldInfo[] _fields;
            private readonly object[] _held;

            internal SettingsBinding(Type settings)
            {
                var fields = new List<FieldInfo>();
                foreach (FieldInfo field in settings.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                {
                    if (field.FieldType == typeof(ConfigFile) || typeof(ConfigEntryBase).IsAssignableFrom(field.FieldType))
                        fields.Add(field);
                }

                if (fields.Count == 0)
                    throw new InvalidOperationException(settings.Name + " holds no ConfigFile or ConfigEntry in a static field.");
                _fields = fields.ToArray();
                _held = new object[_fields.Length];
                var values = new string[_fields.Length];
                for (int i = 0; i < _fields.Length; i++)
                {
                    object value = _fields[i].GetValue(null);
                    _held[i] = value;
                    Bound |= value != null;
                    values[i] = value is ConfigFile file ? Path.GetFileName(file.ConfigFilePath) + (file.SaveOnConfigSet ? " saving" : " not saving")
                        : value is ConfigEntryBase entry ? entry.Definition.Key + " " + entry.BoxedValue
                        : "null";
                }

                Text = settings.Name + (Bound ? ": " + string.Join(", ", values) : " unbound");
            }

            /// <summary>True when any field held a file or an entry.</summary>
            internal bool Bound { get; }

            /// <summary>The fields' values when taken: the file's name and save flag, each entry's key and value.</summary>
            internal string Text { get; }

            /// <summary>True when every field held the same object as in <paramref name="other"/>, the same class taken again.</summary>
            internal bool Same(SettingsBinding other)
            {
                for (int i = 0; i < _held.Length; i++)
                {
                    if (!ReferenceEquals(_held[i], other._held[i]))
                        return false;
                }

                return true;
            }

            /// <summary>Writes every field back as taken; fields taken empty leave the class unbound.</summary>
            internal void Restore()
            {
                for (int i = 0; i < _fields.Length; i++)
                    _fields[i].SetValue(null, _held[i]);
            }

            /// <summary>Empties every field, so the class reads as unbound and its <c>BindConfig</c> binds again.</summary>
            internal void Clear()
            {
                for (int i = 0; i < _fields.Length; i++)
                    _fields[i].SetValue(null, null);
            }
        }
    }
}
