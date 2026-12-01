using System.Collections.Generic;
using BepInEx.Logging;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCore.Diagnostics;
using static TestRun;

namespace ErrorLineRegression
{
    // An allow or deny list entry that matches no moon: a typo is a Warning, an uninstalled mod's moon is not.
    internal static class ConfigEntryRows
    {
        private const string Contract = "Survey";
        private const string ListKey = "MoonAllowList";
        private static readonly string[] Known = { "41 Experimentation", "220 Assurance", "56 Vow" };

        internal static void Run()
        {
            TypoWarnsOnceNamingEntryKeyAndCloseName();
            UninstalledModdedMoonIsNotAWarning();
        }

        private static void TypoWarnsOnceNamingEntryKeyAndCloseName()
        {
            LogGate.ResetForTests();
            var recorder = new LogRecorder();

            ContractConfigWarnings.ReportUnmatched(recorder.Log, Contract, ListKey, "moon", "Experimentaion", Known);
            string line = recorder.Lines.Count == 1 && recorder.Lines[0].Level == LogLevel.Warning ? recorder.Lines[0].Text : null;
            Assert(line != null, "config typo: one Warning; was " + Describe(recorder));
            Assert(line != null && line.Contains("Experimentaion") && line.Contains(ListKey) && line.Contains("41 Experimentation"),
                "config typo: the line names the entry, the config key and the close name; was " + line);

            ContractConfigWarnings.ReportUnmatched(recorder.Log, Contract, ListKey, "moon", "Experimentaion", Known);
            Assert(recorder.Lines.Count == 1, "config typo: the same entry writes nothing again; was " + Describe(recorder));

            LogGate.ClearRound();
            ContractConfigWarnings.ReportUnmatched(recorder.Log, Contract, ListKey, "moon", "Experimentaion", Known);
            Assert(recorder.Lines.Count == 1, "config typo: a new round does not re-arm it (once per session)");

            ContractConfigWarnings.ReportUnmatched(recorder.Log, Contract, ListKey, "moon", "Asurance", Known);
            Assert(recorder.Count(LogLevel.Warning) == 2 && recorder.Lines[1].Text.Contains("220 Assurance"),
                "config typo: another typo gets its own Warning naming its close name; was " + Describe(recorder));

            LogGate.ResetForTests();
            ContractConfigWarnings.ReportUnmatched(recorder.Log, Contract, ListKey, "moon", "Experimentaion", Known);
            Assert(recorder.Count(LogLevel.Warning) == 3, "config typo: a new session writes it again");

            LogGate.ResetForTests();
        }

        private static void UninstalledModdedMoonIsNotAWarning()
        {
            LogGate.ResetForTests();
            var recorder = new LogRecorder();
            const string moddedMoon = "Zzyzx Outpost";

            ContractConfigWarnings.ReportUnmatched(recorder.Log, Contract, ListKey, "moon", moddedMoon, Known);
            Assert(recorder.Count(LogLevel.Warning) == 0 && recorder.Count(LogLevel.Error) == 0,
                "config modded moon: an entry far from every known name is not a Warning or an Error; was " + Describe(recorder));
            Assert(recorder.Count(LogLevel.Info) == 1 && recorder.Lines[0].Text.Contains(moddedMoon),
                "config modded moon: it is one Info naming the entry; was " + Describe(recorder));

            ContractConfigWarnings.ReportUnmatched(recorder.Log, Contract, ListKey, "moon", moddedMoon, Known);
            Assert(recorder.Lines.Count == 1, "config modded moon: the same entry writes nothing again");

            LogGate.ResetForTests();
            ContractConfigWarnings.ReportUnmatched(recorder.Log, Contract, ListKey, "moon", moddedMoon, Known);
            Assert(recorder.Count(LogLevel.Info) == 2 && recorder.Count(LogLevel.Warning) == 0, "config modded moon: a new session writes the Info again");

            LogGate.ResetForTests();
        }

        private static string Describe(LogRecorder recorder)
            => recorder.Lines.Count + " line(s): " + string.Join(" | ", recorder.Lines.ConvertAll(l => l.Level + " " + l.Text));
    }
}
