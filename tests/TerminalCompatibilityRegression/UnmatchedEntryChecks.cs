using System;
using System.Collections.Generic;
using Y4NGZCompany.Contracts._Shared;
using static Checks;

namespace Y4NGZCompany.Tests.TerminalCompatibilityRegression
{
    // Which configured allow or deny entries can never match a moon, so the config warning names them.
    internal static class UnmatchedEntryChecks
    {
        internal static void Run()
        {
            TypoEntryIsReportedAndMatchingEntriesAreNot();
        }

        private static void TypoEntryIsReportedAndMatchingEntriesAreNot()
        {
            const string row = "[1955-C6 UnmatchedEntries]";
            string[] known = { "41 Experimentation", "220 Assurance", "56 Vow" };
            List<string> unmatched = ContractEligibilityService.UnmatchedEntries(
                new[] { "Experimentaion", "Assurance", "41 Experimentation" }, known);

            Assert(unmatched.Count == 1 && unmatched[0] == "Experimentaion",
                row + " the typo entry is returned and entries that match a known moon are not; was [" + string.Join(" | ", unmatched) + "]");
            Assert(ContractEligibilityService.UnmatchedEntries(new[] { "Vow" }, known).Count == 0,
                row + " an entry that matches by moon name without its number is not reported");
            Assert(ContractEligibilityService.UnmatchedEntries(null, known).Count == 0
                    && ContractEligibilityService.UnmatchedEntries(new[] { "Experimentaion" }, null).Count == 0,
                row + " no configured list or no known names reports nothing");
        }
    }
}
