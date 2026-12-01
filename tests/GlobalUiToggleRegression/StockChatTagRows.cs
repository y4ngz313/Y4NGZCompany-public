using System;
using System.Collections.Generic;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// #1882 (R4): the stock chat log under a non-default colour preset. Drives the production
    /// <see cref="StockChatTags"/> (linked) the way <c>ChatCoverage.ApplyStockChatTags</c> does each frame: the log
    /// text is read, resolved, and written back only when the result is another reference. The log text and the
    /// history are minimal stand-ins for <c>HUDManager.chatText</c> and <c>ChatMessageHistory</c>, built the way
    /// <c>HUDManager.AddChatMessage</c> builds them (the exact tags, "\n" before each entry).
    /// </summary>
    internal static class StockChatTagRows
    {
        private const string Name = "<color=#FF0000>";
        private const string Message = "<color=#FFFF00>";
        private const string System = "<color=#7069ff>";

        // The three role tags a preset hands in (any distinct values do; these are Green's Secondary, Ink and Accent).
        private const string GreenSecondary = "<color=#B6FFD8>";
        private const string GreenInk = "<color=#AFF6C3>";
        private const string GreenAccent = "<color=#38E86A>";
        private const string BlueSecondary = "<color=#B5EEFF>";
        private const string BlueInk = "<color=#B0DCFF>";
        private const string BlueAccent = "<color=#3AA8FF>";

        /// <summary>The log and the history it is built from.</summary>
        private sealed class FakeChat
        {
            internal readonly List<string> History = new List<string>();
            internal string LogText = "";

            internal void Say(string author, string text)
            {
                History.Add(Name + author + "</color>: " + Message + "'" + text + "'</color>");
                Rebuild();
            }

            internal void Notice(string text)
            {
                History.Add(System + text + "</color>");
                Rebuild();
            }

            internal void AddRaw(string entry)
            {
                History.Add(entry);
                Rebuild();
            }

            // As AddChatMessage: the text restarts empty and takes "\n" + entry per history entry.
            private void Rebuild()
            {
                LogText = "";
                for (int i = 0; i < History.Count; i++)
                    LogText = LogText + "\n" + History[i];
            }

            /// <summary>One frame of ChatCoverage: read, resolve, write the display only.</summary>
            internal void Frame(StockChatTags tags, bool recolor, string name, string message, string system)
            {
                string shown = LogText;
                string next = tags.Resolve(shown, recolor, name, message, system);
                if (!ReferenceEquals(next, shown))
                    LogText = next;
            }
        }

        internal static void Run(Action<bool, string> assert)
        {
            DefaultPresetLeavesTheTextByteIdentical(assert);
            APresetRecoloursLinesAlreadyInTheHistory(assert);
            SwitchingBackToVanillaRestoresTheExactText(assert);
            AForeignColourTagSurvives(assert);
            TheSystemTagMatchesCaseInsensitively(assert);
            TheStoredHistoryIsNeverWritten(assert);
            ASteadyFrameRewritesNothing(assert);
            VanillaWritingANewLineWhileRecolouredIsTakenAsStock(assert);
            PresetToPresetRebuildsFromTheOriginal(assert);
            MalformedAndTruncatedTagsAreCopied(assert);
        }

        private static FakeChat SampleChat()
        {
            var chat = new FakeChat();
            chat.Say("Lawson", "hello");
            chat.Notice("Quota met");
            chat.Say("Ana", "over here");
            return chat;
        }

        private static void DefaultPresetLeavesTheTextByteIdentical(Action<bool, string> assert)
        {
            FakeChat chat = SampleChat();
            string before = chat.LogText;
            var tags = new StockChatTags();
            for (int frame = 0; frame < 3; frame++)
                chat.Frame(tags, false, GreenSecondary, GreenInk, GreenAccent);
            assert(ReferenceEquals(chat.LogText, before) && string.Equals(chat.LogText, before, StringComparison.Ordinal),
                "R4-CHAT1: the Default preset leaves the log text the same string, byte for byte");
        }

        private static void APresetRecoloursLinesAlreadyInTheHistory(Action<bool, string> assert)
        {
            FakeChat chat = SampleChat();
            var tags = new StockChatTags();
            chat.Frame(tags, true, GreenSecondary, GreenInk, GreenAccent);
            string expected = "\n" + GreenSecondary + "Lawson</color>: " + GreenInk + "'hello'</color>"
                + "\n" + GreenAccent + "Quota met</color>"
                + "\n" + GreenSecondary + "Ana</color>: " + GreenInk + "'over here'</color>";
            assert(chat.LogText == expected,
                "R4-CHAT1: a preset recolours name (Secondary), message (Ink) and system (Accent) lines already in the history");
        }

        private static void SwitchingBackToVanillaRestoresTheExactText(Action<bool, string> assert)
        {
            FakeChat chat = SampleChat();
            string original = chat.LogText;
            var tags = new StockChatTags();
            chat.Frame(tags, true, GreenSecondary, GreenInk, GreenAccent);
            bool recoloured = chat.LogText != original;
            chat.Frame(tags, false, GreenSecondary, GreenInk, GreenAccent);
            assert(recoloured && ReferenceEquals(chat.LogText, original),
                "R4-CHAT1: switching back to Vanilla puts the exact original text back (same string)");
        }

        private static void AForeignColourTagSurvives(Action<bool, string> assert)
        {
            FakeChat chat = new FakeChat();
            chat.AddRaw("<color=#12AB34>[Mod]</color> " + Name + "Lawson</color>: " + Message + "'hi'</color> <color=#ff0000>x</color>");
            var tags = new StockChatTags();
            chat.Frame(tags, true, GreenSecondary, GreenInk, GreenAccent);
            string expected = "\n<color=#12AB34>[Mod]</color> " + GreenSecondary + "Lawson</color>: " + GreenInk
                + "'hi'</color> <color=#ff0000>x</color>";
            assert(chat.LogText == expected,
                "R4-CHAT1: a foreign colour tag (#12AB34, and a lowercase #ff0000) survives unchanged while vanilla's tags recolour");

            var onlyForeign = new FakeChat();
            onlyForeign.AddRaw("<color=#12AB34>a</color> <color=#00FF00>b</color>");
            string before = onlyForeign.LogText;
            onlyForeign.Frame(new StockChatTags(), true, GreenSecondary, GreenInk, GreenAccent);
            assert(ReferenceEquals(onlyForeign.LogText, before),
                "R4-CHAT1: a log with no vanilla tag is not rebuilt (same string)");
        }

        private static void TheSystemTagMatchesCaseInsensitively(Action<bool, string> assert)
        {
            FakeChat chat = new FakeChat();
            chat.AddRaw("<color=#7069ff>one</color>");
            chat.AddRaw("<color=#7069FF>two</color>");
            chat.AddRaw("<color=#7069Ff>three</color>");
            var tags = new StockChatTags();
            chat.Frame(tags, true, GreenSecondary, GreenInk, GreenAccent);
            string expected = "\n" + GreenAccent + "one</color>\n" + GreenAccent + "two</color>\n" + GreenAccent + "three</color>";
            assert(chat.LogText == expected,
                "R4-CHAT1: the system tag #7069FF matches in any letter case and becomes Accent");
        }

        private static void TheStoredHistoryIsNeverWritten(Action<bool, string> assert)
        {
            FakeChat chat = SampleChat();
            string[] history = chat.History.ToArray();
            var tags = new StockChatTags();
            chat.Frame(tags, true, GreenSecondary, GreenInk, GreenAccent);
            chat.Frame(tags, false, GreenSecondary, GreenInk, GreenAccent);
            bool same = history.Length == chat.History.Count;
            for (int i = 0; same && i < history.Length; i++)
                same = ReferenceEquals(history[i], chat.History[i]);
            assert(same, "R4-CHAT1: the stored history is the same strings after a recolour and a restore");
        }

        private static void ASteadyFrameRewritesNothing(Action<bool, string> assert)
        {
            FakeChat chat = SampleChat();
            var tags = new StockChatTags();
            chat.Frame(tags, true, GreenSecondary, GreenInk, GreenAccent);
            string written = chat.LogText;
            chat.Frame(tags, true, GreenSecondary, GreenInk, GreenAccent);
            chat.Frame(tags, true, GreenSecondary, GreenInk, GreenAccent);
            assert(ReferenceEquals(chat.LogText, written),
                "R4-CHAT1: a steady recoloured frame keeps the same string (no rebuild, no allocation)");
        }

        private static void VanillaWritingANewLineWhileRecolouredIsTakenAsStock(Action<bool, string> assert)
        {
            FakeChat chat = SampleChat();
            var tags = new StockChatTags();
            chat.Frame(tags, true, GreenSecondary, GreenInk, GreenAccent);
            chat.Say("Bo", "new");
            string vanilla = chat.LogText;
            chat.Frame(tags, true, GreenSecondary, GreenInk, GreenAccent);
            bool newLineRecoloured = chat.LogText.EndsWith("\n" + GreenSecondary + "Bo</color>: " + GreenInk + "'new'</color>",
                StringComparison.Ordinal) && !chat.LogText.Contains(Name) && !chat.LogText.Contains(Message);

            chat.Say("Cy", "later");
            string vanillaLater = chat.LogText;
            chat.Frame(tags, false, GreenSecondary, GreenInk, GreenAccent);
            assert(newLineRecoloured && ReferenceEquals(chat.LogText, vanillaLater) && vanillaLater != vanilla,
                "R4-CHAT1: a line vanilla adds while recoloured recolours too, and Vanilla then shows vanilla's newest text as written, not the old original");
        }

        private static void PresetToPresetRebuildsFromTheOriginal(Action<bool, string> assert)
        {
            FakeChat viaGreen = SampleChat();
            var tags = new StockChatTags();
            viaGreen.Frame(tags, true, GreenSecondary, GreenInk, GreenAccent);
            viaGreen.Frame(tags, true, BlueSecondary, BlueInk, BlueAccent);

            FakeChat direct = SampleChat();
            direct.Frame(new StockChatTags(), true, BlueSecondary, BlueInk, BlueAccent);
            assert(viaGreen.LogText == direct.LogText,
                "R4-CHAT1: switching from one preset to another equals recolouring the original once (no stale tags)");

            viaGreen.Frame(tags, false, BlueSecondary, BlueInk, BlueAccent);
            assert(viaGreen.LogText == SampleChat().LogText,
                "R4-CHAT1: Blue then Vanilla restores the original text");
        }

        private static void MalformedAndTruncatedTagsAreCopied(Action<bool, string> assert)
        {
            string text = "<color=#FF00 <color=#FF0000 <color=#FF000";
            string result = StockChatTags.Rewrite(text, GreenSecondary, GreenInk, GreenAccent);
            string truncated = StockChatTags.Rewrite("a <color=#FF0000", GreenSecondary, GreenInk, GreenAccent);
            assert(result == text && truncated == "a <color=#FF0000",
                "R4-CHAT1: a tag without its closing '>' or its six digits is copied, not rewritten, and never throws");
        }
    }
}
