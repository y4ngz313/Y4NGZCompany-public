using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Text.RegularExpressions;
using Y4NGZCompany.ShipSystems.ShipTerminal;
using static Checks;

namespace Y4NGZCompany.Tests.TerminalCompatibilityRegression
{
    internal static class HomePromptRows
    {
        // level3's 3270-Regular face after ShipSystems typography: 98.1 / 90 - 0.08 em.
        private const float FixturePitch = 1.01f;
        private const float FixtureSpacing = -0.08f;
        private const float FixtureFontSize = 12.792f;
        private const int GapRows = 1;
        private const int InnerWidth = 22;
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private static Type _sessionType;

        internal static void Run()
        {
            HomePromptIsBoxedUnicode();
            HomePromptIsBoxedAscii();
            TypingKeepsTheBox();
            MoonFooterBytesUnchanged();
            HomeFooterUsesSharedFormat();
            CaretShowsOnlyWhileTyping();
            TypedBarIsTheScreenSuffix();
            RowPitchMatchesLineAdvance();
            bool unicode = (bool)GlyphsType.GetProperty("UnicodeEnabled", Members).GetValue(null);
            try
            {
                TypedBoxRendersWhole();
                ScreenRowsArithmetic();
                HomePinnedToBottom();
                LongListKeepsBox();
                OtherPagesPinHint();
            }
            finally
            {
                Commit(unicode);
            }
            Console.WriteLine("PASS 13 Home prompt rows [1560-S2-R1..R7, 1560-F1-R1, 1560-F4-R1..R5]");
        }

        private static void HomePromptIsBoxedUnicode()
        {
            const string row = "[1560-S2-R1 HomePromptIsBoxedUnicode]";
            TerminalGlyphs.Commit(true);
            string block = TerminalSession.BuildHomePromptBlock(null, FixturePitch, GapRows);
            string[] lines = Lines(Plain(block));

            Equal(5, lines.Length, row + " The footer, blank gap and box must occupy exactly five lines");
            Equal(string.Empty, lines[1], row + " One blank row must separate the footer and box");
            Equal("  ┌────────────────────────┐", lines[2], row + " The Unicode top edge must frame the prompt");
            Equal("  │ [TAB] type a command   │", lines[3], row + " The menu prompt must sit inside Unicode borders");
            Equal("  └────────────────────────┘", lines[4], row + " The Unicode bottom edge must close the box");
            Equal(lines[2].Length, lines[3].Length, row + " The prompt and top edge must have equal plain widths");
            Equal(lines[2].Length, lines[4].Length, row + " The top and bottom edges must have equal plain widths");
        }

        private static void HomePromptIsBoxedAscii()
        {
            const string row = "[1560-S2-R2 HomePromptIsBoxedAscii]";
            TerminalGlyphs.Commit(false);
            string block = TerminalSession.BuildHomePromptBlock(null, FixturePitch, GapRows);
            string plain = Plain(block);
            string[] lines = Lines(plain);

            Equal(5, lines.Length, row + " The ASCII footer, blank gap and box must occupy exactly five lines");
            Equal(string.Empty, lines[1], row + " One blank row must separate the ASCII footer and box");
            Equal("  +------------------------+", lines[2], row + " The ASCII top edge must frame the prompt");
            Equal("  | [TAB] type a command   |", lines[3], row + " The menu prompt must sit inside ASCII borders");
            Equal("  +------------------------+", lines[4], row + " The ASCII bottom edge must close the box");
            Equal(lines[2].Length, lines[3].Length, row + " The ASCII prompt and top edge must have equal plain widths");
            Equal(lines[2].Length, lines[4].Length, row + " The ASCII top and bottom edges must have equal plain widths");
            foreach (char character in plain)
                Assert(character < 128, row + " The ASCII fallback must not emit non-ASCII characters");
        }

        private static void TypingKeepsTheBox()
        {
            const string row = "[1560-S2-R3 TypingKeepsTheBox]";
            TypedLayout(row, true);
            TypedLayout(row, false);
        }

        private static void TypedLayout(string row, bool unicode)
        {
            string kind = unicode ? "Unicode" : "ASCII";
            TerminalGlyphs.Commit(unicode);
            string[] menuLines = Lines(Plain(TerminalSession.BuildHomePromptBlock(null, FixturePitch, GapRows)));
            string typedBlock = TerminalSession.BuildHomePromptBlock("route titan", FixturePitch, GapRows);
            string[] typedRaw = Lines(typedBlock);
            string[] typedLines = Lines(Plain(typedBlock));

            Equal(4, typedLines.Length, row + $" The typed {kind} block must be a footer, blank gap, top rule and final caret line");
            Equal("  ENTER run   ESC cancel", typedLines[0], row + $" The typed {kind} footer must show the typing keys");
            Equal(string.Empty, typedLines[1], row + $" The typed {kind} footer must retain its blank gap");
            string[] ruleOverlays = typedRaw[2].Split(new[] { "<pos=0>" }, StringSplitOptions.None);
            Equal(2, ruleOverlays.Length, row + $" The typed {kind} top line must carry both horizontal edges");
            Equal(menuLines[2], Plain(ruleOverlays[0]), row + $" Typing must retain the menu's {kind} top edge");
            Equal(menuLines[4], Plain(ruleOverlays[1]), row + $" Typing must retain the menu's {kind} bottom edge on the top source line");
            string[] caretOverlays = typedRaw[3].Split(new[] { "<pos=0>" }, StringSplitOptions.None);
            Equal(2, caretOverlays.Length, row + $" The typed {kind} caret line must carry only the side borders and command");
            string vertical = unicode ? "│" : "|";
            Equal("  " + vertical + new string(' ', menuLines[2].Length - 4) + vertical, Plain(caretOverlays[0]),
                row + $" The typed {kind} side borders must retain the blank interior behind the command");
            Equal(menuLines[3].Length, Plain(caretOverlays[0]).Length,
                row + $" The typed {kind} interior must keep the menu interior's width");
            Equal("    > route titan", caretOverlays[1],
                row + $" The typed {kind} command must be the final bytes, aligned with the menu's [TAB]");
            Equal(menuLines[3].IndexOf("[TAB]", StringComparison.Ordinal), caretOverlays[1].IndexOf('>'),
                row + $" The typed {kind} caret column must match the menu's [TAB] column");

            const string longBar = "0123456789012345678901234567890123456789";
            string longBlock = TerminalSession.BuildHomePromptBlock(longBar, FixturePitch, GapRows);
            Equal(typedLines.Length, Lines(longBlock).Length, row + $" A long {kind} command must not add more lines");
            Equal(typedBlock.Substring(0, typedBlock.Length - "route titan".Length),
                longBlock.Substring(0, longBlock.Length - longBar.Length),
                row + $" A long {kind} command must not move or resize the footer and box");
        }

        private static void MoonFooterBytesUnchanged()
        {
            const string row = "[1560-S2-R4 MoonFooterBytesUnchanged]";
            // Captured by compiling the base 125def91 footer and glyph properties with the palette stub. #1904 S5
            // replaced the rail's "panel" footer with the two-list footer: four hints, two columns apart.
            TerminalGlyphs.Commit(true);
            Equal("  <color=#WHITE>↑↓</color><color=#CHROME> move   </color><color=#WHITE>ENTER</color><color=#CHROME> route   </color><color=#WHITE>ESC</color><color=#CHROME> back</color>",
                TerminalSession.BuildKeyHintFooter(TerminalSession.MoonKeyHints(true)),
                row + " The Unicode standalone footer must preserve the base bytes");
            Equal(TerminalSession.BuildKeyHintFooter(TerminalSession.MoonKeyHints(true)), TerminalSession.MoonKeyHintFooter(true),
                row + " The Unicode page footer without LethalConstellations must be the standalone footer");
            Equal("  <color=#WHITE>↑↓</color><color=#CHROME> move  </color><color=#WHITE>◄►</color><color=#CHROME> list  </color><color=#WHITE>ENTER</color><color=#CHROME> route  </color><color=#WHITE>ESC</color><color=#CHROME> back</color>",
                TerminalSession.MoonKeyHintFooter(false),
                row + " The Unicode two-list footer must read move, list, route, back two columns apart");

            TerminalGlyphs.Commit(false);
            Equal("  <color=#WHITE>^v</color><color=#CHROME> move   </color><color=#WHITE>ENTER</color><color=#CHROME> route   </color><color=#WHITE>ESC</color><color=#CHROME> back</color>",
                TerminalSession.BuildKeyHintFooter(TerminalSession.MoonKeyHints(true)),
                row + " The ASCII standalone footer must preserve the base bytes");
            Equal(TerminalSession.BuildKeyHintFooter(TerminalSession.MoonKeyHints(true)), TerminalSession.MoonKeyHintFooter(true),
                row + " The ASCII page footer without LethalConstellations must be the standalone footer");
            Equal("  <color=#WHITE>^v</color><color=#CHROME> move  </color><color=#WHITE><></color><color=#CHROME> list  </color><color=#WHITE>ENTER</color><color=#CHROME> route  </color><color=#WHITE>ESC</color><color=#CHROME> back</color>",
                TerminalSession.MoonKeyHintFooter(false),
                row + " The ASCII two-list footer must read move, list, route, back two columns apart");
        }

        private static void HomeFooterUsesSharedFormat()
        {
            const string row = "[1560-S2-R5 HomeFooterUsesSharedFormat]";
            const string unicode = "  <color=#WHITE>↑↓</color><color=#CHROME> move   </color><color=#WHITE>ENTER</color><color=#CHROME> open   </color><color=#WHITE>TAB</color><color=#CHROME> type</color>";
            const string ascii = "  <color=#WHITE>^v</color><color=#CHROME> move   </color><color=#WHITE>ENTER</color><color=#CHROME> open   </color><color=#WHITE>TAB</color><color=#CHROME> type</color>";

            TerminalGlyphs.Commit(true);
            Equal(unicode, TerminalSession.BuildKeyHintFooter(TerminalSession.HomeKeyHints()),
                row + " The Unicode Home footer must use shared key and verb formatting");
            Equal(unicode, Lines(TerminalSession.BuildHomePromptBlock(null, FixturePitch, GapRows))[0],
                row + " The Unicode Home block must start with its shared footer");

            TerminalGlyphs.Commit(false);
            Equal(ascii, TerminalSession.BuildKeyHintFooter(TerminalSession.HomeKeyHints()),
                row + " The ASCII Home footer must use shared key and verb formatting");
            Equal(ascii, Lines(TerminalSession.BuildHomePromptBlock(null, FixturePitch, GapRows))[0],
                row + " The ASCII Home block must start with its shared footer");

            var typingHints = TerminalSession.TypingKeyHints();
            const string typedFooter = "  <color=#WHITE>ENTER</color><color=#CHROME> run   </color><color=#WHITE>ESC</color><color=#CHROME> cancel</color>";
            TerminalGlyphs.Commit(true);
            string[] unicodeTyped = Lines(TerminalSession.BuildHomePromptBlock("route titan", FixturePitch, GapRows));
            Equal(typedFooter, unicodeTyped[0],
                row + " The typed Unicode footer must show the typing keys in the shared key and verb format");
            Equal("</line-height>  <color=#CHROME>│</color>" + new string(' ', 24) + "<color=#CHROME>│</color>",
                unicodeTyped[3].Split(new[] { "<pos=0>" }, StringSplitOptions.None)[0],
                row + " The typed Unicode box must keep chrome side borders behind the command");
            TerminalGlyphs.Commit(false);
            string[] asciiTyped = Lines(TerminalSession.BuildHomePromptBlock("route titan", FixturePitch, GapRows));
            Equal(typedFooter, asciiTyped[0],
                row + " The typed ASCII footer must show the typing keys in the shared key and verb format");
            Equal("</line-height>  <color=#CHROME>|</color>" + new string(' ', 24) + "<color=#CHROME>|</color>",
                asciiTyped[3].Split(new[] { "<pos=0>" }, StringSplitOptions.None)[0],
                row + " The typed ASCII box must keep chrome side borders behind the command");
            Equal(22, TerminalSession.KeyHintsWidth(typingHints),
                row + " The typing keys must occupy twenty-two plain columns");
        }

        private static void CaretShowsOnlyWhileTyping()
        {
            const string row = "[1560-S2-R6 CaretShowsOnlyWhileTyping]";
            TerminalGlyphs.Commit(true);
            var machine = new TerminalInputMachine();
            Equal(TerminalInputState.Inactive, machine.State, row + " A new machine must start inactive");
            Assert(machine.CaretVisible, row + " An inactive machine must leave vanilla's caret visible");
            machine.Begin(true);
            Assert(!machine.CaretVisible, row + " Opening the menu must hide the caret");
            machine.Key(TerminalKey.Tab, true);
            Assert(machine.CaretVisible, row + " Tab must show the caret while typing");
            machine.Key(TerminalKey.Escape, true);
            Assert(!machine.CaretVisible, row + " Escape from the empty bar must hide the menu caret");
            Equal(TerminalInputCommand.None, machine.TypeChar('r'), row + " A letter in the menu must not start typing");
            Assert(!machine.CaretVisible, row + " A letter in the menu must leave the caret hidden");
            machine.Key(TerminalKey.Tab, true);
            Assert(machine.CaretVisible, row + " Tab must show the caret again for the typed command");
            machine.Key(TerminalKey.Escape, true);
            Assert(!machine.CaretVisible, row + " Escape from the typed command must hide the menu caret");
            machine.End();
            Assert(machine.CaretVisible, row + " Ending the session must leave vanilla's caret visible");
        }

        private static void TypedBarIsTheScreenSuffix()
        {
            const string row = "[1560-S2-R7 TypedBarIsTheScreenSuffix]";
            TerminalGlyphs.Commit(true);
            foreach (string bar in new[] { "route titan", "0123456789012345678901234567890123456789", "tp Alice", "help " })
            {
                string screen = "Frame text" + Environment.NewLine + TerminalSession.BuildHomePromptBlock(bar, FixturePitch, GapRows);
                Equal(bar, screen.Substring(screen.Length - bar.Length),
                    row + " Vanilla ParsePlayerSentence and TerminalStuff/OpenLib GetCleanedScreenText must read the command from the last textAdded characters");

                const string positionTag = "<pos=0>";
                int tagStart = screen.LastIndexOf(positionTag, StringComparison.Ordinal);
                Assert(tagStart >= 0, row + " The caret line must reset its column before the typed command");
                Equal("    > " + bar, screen.Substring(tagStart + positionTag.Length),
                    row + " Only four spaces, the bar prefix and command may follow the final column reset; no tag or newline follows the bar");
            }
        }

        private static void RowPitchMatchesLineAdvance()
        {
            const string row = "[1560-F1-R1 RowPitchMatchesLineAdvance]";
            Near(FixturePitch, Pitch(98.1f, 90f, 1f, -8f, 0f),
                row + " The measured face and ShipSystems spacing must advance 1.01 em per row");
            Near(1.12f, Pitch(120f, 100f, 1f, -8f, 0f),
                row + " Line height 1.2 em with spacing -0.08 em must advance 1.12 em");
            Near(1.37f, Pitch(130f, 90f, 0.9f, -5f, 12f),
                row + " Scaled face height and paragraph spacing must both contribute to the row pitch");
            Near(0.96f, Pitch(120f, 0f, 1f, -4f, 0f),
                row + " A non-positive point size must fall back to a one em face line height");
            Near(0.96f, Pitch(120f, 100f, 0f, -4f, 0f),
                row + " A non-positive scale must fall back to a one em face line height");

            Equal("<voffset=-2.24em>", (string)CallStatic("BoxBottomDropTag", 1.12f),
                row + " The bottom edge must drop two rows from the top rule in em");
            CultureInfo saved = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("de-DE");
                Equal("<voffset=-2.24em>", (string)CallStatic("BoxBottomDropTag", 1.12f),
                    row + " A comma-decimal culture must still emit a period in the tag");
                Assert(Prompt("moons", 1.12f).Contains("<voffset=-2.24em>", StringComparison.Ordinal),
                    row + " The typed block must emit the period tag under a comma-decimal culture");
            }
            finally
            {
                CultureInfo.CurrentCulture = saved;
            }
        }

        private static void TypedBoxRendersWhole()
        {
            const string row = "[1560-F4-R1 TypedBoxRendersWhole]";
            object session = NewListSession("Home", 0);
            foreach (float[] metrics in new[]
            {
                new[] { 98.1f, 90f, 1f, -8f, 0f },
                new[] { 120f, 100f, 1f, -8f, 0f },
            })
            {
                float pitch = Pitch(metrics[0], metrics[1], metrics[2], metrics[3], metrics[4]);
                float spacing = (metrics[3] + metrics[4]) / 100f;
                Set(session, "_rowPitchEm", pitch);
                foreach (bool unicode in new[] { true, false })
                {
                    Commit(unicode);
                    foreach (string bar in new[] { "help", string.Empty, "help " })
                    {
                        string block = Prompt(bar, pitch);
                        Dictionary<(int Row, int Column), char> cells = ModelRows(block, pitch, spacing, row,
                            out var caret, out int lastLineBottom);
                        AssertBox(cells, 2, unicode, bar, row);
                        AssertScreenExtent(session, bar, pitch, cells, lastLineBottom, 31, row);
                        string[] source = Lines(block);
                        Equal(4, source.Length, row + " The typed block must end on the source line immediately after the top rule");
                        Equal((3, 3), caret,
                            row + " The final character's caret must span only the interior row, including an empty bar or trailing space");
                    }
                }
            }
        }

        private static void ScreenRowsArithmetic()
        {
            const string row = "[1560-F4-R2 ScreenRowsArithmetic]";
            float pitch = Pitch(98.1f, 90f, 1f, -8f, 0f);
            float extent = (float)CallStatic("FaceExtentEm", 72f, -18f, 90f, 1f);
            Near(1f, extent, row + " The measured ascent and descent must occupy one em");
            Equal(31, (int)CallStatic("ScreenRowsFor", 416.8f, 13f, 0f, 0f, 12.792f, pitch, extent),
                row + " The measured viewport, field insets and preferred height must fit exactly 31 rows");
            Equal(32, (int)CallStatic("ScreenRowsFor", 426.4f, 13f, 0f, 0f, 12.792f, pitch, extent),
                row + " The next viewport boundary must admit the 32nd row");
        }

        private static void HomePinnedToBottom()
        {
            const string row = "[1560-F4-R3 HomePinnedToBottom]";
            foreach (bool unicode in new[] { true, false })
            {
                Commit(unicode);
                object session = NewListSession("Home", 10);
                string menu = Raw(session);
                foreach (string bar in new[] { null, "help", string.Empty, "help " })
                {
                    string text = bar == null ? menu : Raw(session, bar);
                    Dictionary<(int Row, int Column), char> cells = ModelRows(text, FixturePitch, FixtureSpacing, row,
                        out _, out int lastLineBottom);
                    AssertScreenExtent(session, bar, FixturePitch, cells, lastLineBottom, 31, row);
                    Equal(31, VisualRows(cells), row + " Menu and Typed must both fit the visible 31-row screen");
                    AssertBox(cells, 28, unicode, bar, row);
                    AssertHomeFooterGap(cells, 28, unicode, bar != null, row);
                    if (bar == null)
                    {
                        Assert(VisualLine(cells, 29).Contains("[TAB] type a command", StringComparison.Ordinal),
                            row + " The menu hint must occupy the box's interior on row 29");
                    }
                    else
                    {
                        Assert(text.EndsWith("    > " + bar, StringComparison.Ordinal),
                            row + " The typed command must end the screen with nothing after it");
                    }
                }
                Equal(menu, Raw(session), row + " Leaving typing must restore the same pinned menu without moving its box");
            }
        }

        private static void LongListKeepsBox()
        {
            const string row = "[1560-F4-R4 LongListKeepsBox]";
            Commit(true);
            object session = NewListSession("Home", 30);
            Set(session, "_screenRows", 20);
            Set(session, "_selected", 15);
            string title = (string)Invoke(SessionType, session, "GetTitle");
            foreach (string bar in new[] { null, "help" })
            {
                string text = Raw(session, bar);
                Dictionary<(int Row, int Column), char> cells = ModelRows(text, FixturePitch, FixtureSpacing, row,
                    out _, out int lastLineBottom);
                AssertScreenExtent(session, bar, FixturePitch, cells, lastLineBottom, 20, row);
                Equal(20, VisualRows(cells), row + " A long list must stay inside the smaller measured viewport");
                AssertBox(cells, 17, true, bar, row);
                AssertHomeFooterGap(cells, 17, true, bar != null, row);
                string[] lines = Lines(Plain(text));
                Equal(string.Empty, lines[0], row + " The smaller list window must preserve the leading blank row");
                Assert(lines[1].Contains(title, StringComparison.Ordinal),
                    row + " The list must shrink instead of trimming the Home title");
                Equal(string.Empty, lines[2], row + " The blank row after the title must survive");
                int visibleRows = 0;
                foreach (string line in lines)
                    if (line.StartsWith("> Row ", StringComparison.Ordinal) || line.StartsWith("  Row ", StringComparison.Ordinal))
                        visibleRows++;
                // 20 screen - 1 gap - 3 box - 5 fixed frame rows - 2 scroll markers = 9.
                Equal(9, visibleRows,
                    row + " Removing the credits/blank pair must leave nine list rows without sacrificing the frame or prompt");
                Assert(Array.Exists(lines, line => Regex.IsMatch(line, @"^\s*↓ \d+ more$")),
                    row + " Rows below the visible list must retain their down-arrow more line");
                Assert(Array.Exists(lines, line => line == "> Row 16"),
                    row + " The selected middle row must remain visible rather than being trimmed away for the prompt");
            }
        }

        private static void OtherPagesPinHint()
        {
            const string row = "[1560-F4-R5 OtherPagesPinHint]";
            Commit(true);
            AssertPinnedHint(NewListSession("Other", 10), 31, "Row 10", false, row);
            foreach (int screenRows in new[] { 31, 24, 15 })
            {
                AssertPinnedHint(LedgerFrameRows.StoreFixture(), screenRows, "ENTER buy", true, row);
                AssertPinnedHint(LedgerFrameRows.SectionsFixture(withLgu: false), screenRows, "ENTER install", true, row);
            }
        }

        private static void AssertPinnedHint(object session, int screenRows, string lastBodyText, bool ledger, string row)
        {
            Set(session, "_screenRows", screenRows);
            Equal(screenRows, Property(session, "ScreenRows"), row + " The fixture must use its supplied viewport height");
            foreach (string bar in new[] { null, "help" })
            {
                string text = Raw(session, bar);
                Dictionary<(int Row, int Column), char> cells = ModelRows(text, FixturePitch, FixtureSpacing, row,
                    out _, out int lastLineBottom);
                AssertScreenExtent(session, bar, FixturePitch, cells, lastLineBottom, screenRows, row);
                string[] lines = Lines(Plain(text));
                Equal(screenRows, lines.Length, row + " The page body, gap and prompt must exactly fill the measured viewport");
                Equal(string.Empty, lines[screenRows - 2], row + " The row above the pinned hint must stay blank");
                Equal(bar == null ? "  [TAB] type a command" : "> help", lines[screenRows - 1],
                    row + " The last screen row must contain only the menu hint or typed bar");
                int lastBodyRow = screenRows - 2;
                while (lastBodyRow >= 0 && string.IsNullOrWhiteSpace(lines[lastBodyRow]))
                    lastBodyRow--;
                Assert(lastBodyRow >= 0 && lines[lastBodyRow].Contains(lastBodyText, StringComparison.Ordinal),
                    row + " The page's last body content must survive immediately above the blank gap");
                if (ledger)
                    Equal(screenRows - 3, lastBodyRow, row + " The ledger key footer must sit immediately before the one-row gap");
                // OTHER has no key footer: its final list row is the last non-blank body row.
                if (bar != null)
                {
                    string prefix = (string)SessionType.GetField("BarPrefix", Members).GetRawConstantValue();
                    Assert(text.EndsWith(prefix + bar, StringComparison.Ordinal),
                        row + " The typed bar must remain the final bytes, including on a smaller ledger");
                }
            }
        }

        internal static void AssertHomeViewport(object session, string text, string bar, int screenRows, string row)
        {
            Dictionary<(int Row, int Column), char> cells = ModelRows(text, FixturePitch, FixtureSpacing, row,
                out _, out int lastLineBottom);
            AssertScreenExtent(session, bar, FixturePitch, cells, lastLineBottom, screenRows, row);
            Equal(screenRows, VisualRows(cells), row + " Home must fill its measured viewport");
            AssertBox(cells, screenRows - 3, true, bar, row);
            AssertHomeFooterGap(cells, screenRows - 3, true, bar != null, row);
        }

        private static void AssertBox(Dictionary<(int Row, int Column), char> cells, int top, bool unicode, string bar, string row)
        {
            Equal(BoxRule(unicode, true), VisualLine(cells, top), row + " The complete top rule must occupy its pinned row");
            char vertical = unicode ? '│' : '|';
            Assert(cells.TryGetValue((top + 1, 2), out char left) && left == vertical
                && cells.TryGetValue((top + 1, InnerWidth + 5), out char right) && right == vertical,
                row + " Both interior side borders must remain at columns 2 and inner+5");
            string interior = bar == null ? "[TAB] type a command" : "> " + bar;
            Equal("  " + vertical + " " + interior.PadRight(InnerWidth) + " " + vertical, VisualLine(cells, top + 1),
                row + " The command or menu hint must sit inside both side borders without overwriting them");
            if (bar != null)
                Assert(cells.TryGetValue((top + 1, 4), out char marker) && marker == '>',
                    row + " The typed prompt marker must stay in column 4");
            Equal(BoxRule(unicode, false), VisualLine(cells, top + 2), row + " Every bottom-rule glyph must remain visible");
            Equal(top + 3, VisualRows(cells), row + " The bottom rule must be the last visual row, never outside the screen");
        }

        private static void AssertHomeFooterGap(Dictionary<(int Row, int Column), char> cells, int top, bool unicode, bool typed, string row)
        {
            int footer = top - 1;
            while (footer >= 0 && VisualLine(cells, footer).Length == 0)
                footer--;
            Assert(footer >= 0 && top - footer - 1 >= GapRows,
                row + " At least one completely blank row must separate the footer and box top");
            string expected = typed ? "  ENTER run   ESC cancel" : "  " + (unicode ? "↑↓" : "^v") + " move   ENTER open   TAB type";
            Equal(expected, VisualLine(cells, footer), row + " The key footer must be the last non-blank row above the box");
        }

        private static string BoxRule(bool unicode, bool top)
        {
            return "  " + (unicode ? (top ? "┌" : "└") : "+")
                + new string(unicode ? '─' : '-', InnerWidth + 2)
                + (unicode ? (top ? "┐" : "┘") : "+");
        }

        /// <summary>
        /// Uses the last source line and the session's bottom margin to bound drawing and scrolling.
        /// </summary>
        private static void AssertScreenExtent(object session, string bar, float pitch,
            Dictionary<(int Row, int Column), char> cells, int lastLineBottom, int screenRows, string row)
        {
            float margin = (float)Invoke(SessionType, session, "TypedBoxMargin", bar, FixtureFontSize);
            double marginRows = margin / (pitch * FixtureFontSize);
            double roundedMargin = Math.Round(marginRows);
            Assert(Math.Abs(marginRows - roundedMargin) < 1e-3,
                row + " The bottom margin must span an integral number of natural rows");
            int extentRows = lastLineBottom + 1 + (int)roundedMargin;
            int drawnRows = VisualRows(cells);
            Assert(drawnRows <= extentRows,
                row + $" Nothing clipped: drawing reaches row {drawnRows - 1}, beyond the content extent at row {extentRows - 1}");
            Assert(extentRows <= screenRows,
                row + $" Nothing scrolls: the {extentRows}-row content extent must fit the {screenRows}-row screen");
        }

        /// <summary>
        /// Models TMP cells, the final character's caret rows and the last source line's visual bottom.
        /// Natural line feeds include lowered glyph descenders; driven line heights in em or percent
        /// override that advance. Whitespace after the first character inherits the line's accumulated
        /// height for its caret. Colours and other non-layout tags do not occupy cells.
        /// </summary>
        private static Dictionary<(int Row, int Column), char> ModelRows(string text, float pitch, float spacing, string rule,
            out (int Top, int Bottom) caret, out int lastLineBottom)
        {
            var cells = new Dictionary<(int Row, int Column), char>();
            double baseline = 0;
            double drivenAdvance = 1;
            bool driven = false;
            int offset = 0;
            int column = 0;
            int loweredGlyphRows = 0;
            int highestRow = int.MaxValue;
            int lowestRow = int.MinValue;
            int charactersOnLine = 0;
            caret = (0, 0);
            for (int index = 0; index < text.Length; index++)
            {
                char character = text[index];
                if (character == '\r')
                    continue;
                if (character == '\n')
                {
                    baseline += driven ? drivenAdvance : 1 + loweredGlyphRows;
                    column = 0;
                    loweredGlyphRows = 0;
                    highestRow = int.MaxValue;
                    lowestRow = int.MinValue;
                    charactersOnLine = 0;
                    continue;
                }
                if (character == '<')
                {
                    int end = text.IndexOf('>', index);
                    if (end >= 0)
                    {
                        string tag = text.Substring(index + 1, end - index - 1);
                        if (tag == "pos=0")
                            column = 0;
                        else if (tag.StartsWith("voffset=", StringComparison.Ordinal))
                        {
                            double shift = -TagNumber(tag, "voffset=", 2) / pitch;
                            double rounded = Math.Round(shift);
                            Assert(Math.Abs(shift - rounded) < 0.01,
                                rule + " A voffset must move glyphs by an integral number of fixture rows");
                            offset = (int)rounded;
                        }
                        else if (tag == "/voffset")
                            offset = 0;
                        else if (tag.StartsWith("line-height=", StringComparison.Ordinal))
                        {
                            bool percent = tag.EndsWith("%", StringComparison.Ordinal);
                            double height = TagNumber(tag, "line-height=", percent ? 1 : 2);
                            if (percent)
                                height = height / 100 * (pitch - spacing);
                            drivenAdvance = (height + spacing) / pitch;
                            driven = true;
                        }
                        else if (tag == "/line-height")
                            driven = false;
                        index = end;
                        continue;
                    }
                }
                int visualRow = (int)Math.Round(baseline) + offset;
                highestRow = Math.Min(highestRow, visualRow);
                lowestRow = Math.Max(lowestRow, visualRow);
                caret = char.IsWhiteSpace(character) && charactersOnLine > 0
                    ? (highestRow, lowestRow) : (visualRow, visualRow);
                if (character != ' ')
                {
                    var cell = (Row: visualRow, Column: column);
                    Assert(!cells.ContainsKey(cell),
                        rule + $" Two visible glyphs overlap at visual row {cell.Row}, column {cell.Column}");
                    cells.Add(cell, character);
                    loweredGlyphRows = Math.Max(loweredGlyphRows, offset);
                }
                charactersOnLine++;
                column++;
            }
            lastLineBottom = (int)Math.Round(baseline) + loweredGlyphRows;
            return cells;
        }

        private static double TagNumber(string tag, string prefix, int unitLength)
        {
            return double.Parse(tag.Substring(prefix.Length, tag.Length - prefix.Length - unitLength), CultureInfo.InvariantCulture);
        }

        private static int VisualRows(Dictionary<(int Row, int Column), char> cells)
        {
            int rows = 0;
            foreach ((int row, int column) in cells.Keys)
                rows = Math.Max(rows, row + 1);
            return rows;
        }

        private static string VisualLine(Dictionary<(int Row, int Column), char> cells, int row)
        {
            int width = 0;
            foreach ((int cellRow, int column) in cells.Keys)
                if (cellRow == row)
                    width = Math.Max(width, column + 1);
            var line = new char[width];
            Array.Fill(line, ' ');
            foreach (KeyValuePair<(int Row, int Column), char> cell in cells)
                if (cell.Key.Row == row)
                    line[cell.Key.Column] = cell.Value;
            return new string(line);
        }

        // Reuse the ledger fixture's ShipSystemsUnderTest loader and dependency resolver.
        private static Type SessionType => _sessionType ?? (_sessionType = LedgerFrameRows.StoreFixture().GetType());
        private static Type GlyphsType => SessionType.Assembly.GetType("Y4NGZCompany.ShipSystems.ShipTerminal.TerminalGlyphs", true);

        private static object Invoke(Type type, object target, string method, params object[] arguments)
        {
            MethodInfo info = type.GetMethod(method, Members);
            if (info == null)
                throw new MissingMethodException(type.FullName, method);
            try
            {
                return info.Invoke(target, arguments);
            }
            catch (TargetInvocationException exception)
            {
                ExceptionDispatchInfo.Capture(exception.InnerException).Throw();
                throw;
            }
        }

        private static object CallStatic(string method, params object[] arguments)
            => Invoke(SessionType, null, method, arguments);

        private static void Set(object target, string field, object value)
            => target.GetType().GetField(field, Members).SetValue(target, value);

        private static int Property(object target, string property)
            => (int)target.GetType().GetProperty(property, Members).GetValue(target);

        private static void Commit(bool unicode)
            => Invoke(GlyphsType, null, "Commit", unicode);

        private static float Pitch(float height, float pointSize, float scale, float lineSpacing, float paragraphSpacing)
            => (float)CallStatic("RowPitchEm", height, pointSize, scale, lineSpacing, paragraphSpacing);

        private static string Prompt(string bar, float pitch)
            => (string)CallStatic("BuildHomePromptBlock", bar, pitch, GapRows);

        private static string Raw(object session, string bar = null)
            => (string)Invoke(session.GetType(), session, "BuildScreenText", bar);

        internal static object NewListSession(string view, int count)
        {
            object session = RuntimeHelpers.GetUninitializedObject(SessionType);
            Type viewType = SessionType.GetField("_view", Members).FieldType;
            Set(session, "_view", Enum.Parse(viewType, view));
            Type menuRowType = SessionType.Assembly.GetType("Y4NGZCompany.ShipSystems.ShipTerminal.MenuRow", true);
            IList rows = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(menuRowType));
            for (int index = 0; index < count; index++)
            {
                object menuRow = Activator.CreateInstance(menuRowType, Members, null,
                    new object[] { "Row " + (index + 1).ToString("00"), null, true, false, false, false, null }, null);
                rows.Add(menuRow);
            }
            Set(session, "_rows", rows);
            return session;
        }

        private static void Near(float expected, float actual, string message)
        {
            if (Math.Abs(expected - actual) > 1e-4f)
                throw new InvalidOperationException(message + $" (expected {expected}, got {actual})");
        }

        private static string Plain(string text)
        {
            return Regex.Replace(text, "<[^>]*>", string.Empty);
        }

        private static string[] Lines(string text)
        {
            return text.Replace("\r", string.Empty).Split('\n');
        }

        private static void Equal<T>(T expected, T actual, string message)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new InvalidOperationException(message + "\nExpected: " + expected + "\nActual: " + actual);
        }
    }
}
