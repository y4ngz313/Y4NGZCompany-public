using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCompany.Contracts.Lgu;

// #1614: exercise the real LGU rows and formatter so a provider cannot silently double a counter.
internal static class LguObjectiveLineChecks
{
    private static bool CountersAppearOnce(IReadOnlyList<MoonContractObjective> rows, params string[] expectedCounters)
    {
        int counter = 0;
        foreach (var row in rows)
        {
            string formatted = ContractHudObjectivePresentation.WithCounter(row);
            if (row.Total <= 1)
            {
                if (formatted != ContractHudObjectivePresentation.Escape(row.Text))
                    return false;
                continue;
            }

            if (counter >= expectedCounters.Length || Regex.IsMatch(row.Text, @"\d+/\d+"))
                return false;
            string expected = expectedCounters[counter++];
            int first = formatted.IndexOf(expected, StringComparison.Ordinal);
            if (first < 0 || formatted.IndexOf(expected, first + expected.Length, StringComparison.Ordinal) >= 0
                || Regex.Matches(formatted, @"\d+/\d+").Count != 1)
                return false;
        }

        return counter == expectedCounters.Length;
    }

    private static bool HasOrder(
        IReadOnlyList<MoonContractObjective> rows, params (string Key, MoonContractObjectiveKind Kind)[] expected)
    {
        if (rows.Count != expected.Length)
            return false;
        for (int i = 0; i < rows.Count; i++)
        {
            if (rows[i].Key != expected[i].Key || rows[i].Kind != expected[i].Kind)
                return false;
        }

        return true;
    }

    private static bool StatusReadsAs(MoonContractObjective row, string text, bool complete)
        => row.Text == text && row.Kind == MoonContractObjectiveKind.Status && row.IsComplete == complete
            && !row.IsFailed && !row.Lethal;

    private static bool StatusIdentifiersFollowOutcome()
    {
        foreach (string missing in new[] { string.Empty, null })
        {
            foreach (bool complete in new[] { false, true })
            {
                var exorcism = LguContractObjectiveLines.Exorcism(true, missing, complete, complete ? 4 : 2, 4, false);
                var defusal = LguContractObjectiveLines.Defusal(true, missing, "DETONATION \u00B7 04:12", complete, complete ? 4 : 1, 4, false);
                if (!StatusReadsAs(exorcism[1], "DEMON \u00B7 UNKNOWN", complete)
                    || !StatusReadsAs(defusal[1], "SERIAL \u00B7 UNKNOWN", complete)
                    || !StatusReadsAs(defusal[2], "DETONATION \u00B7 04:12", complete))
                    return false;
            }
        }

        var knownDemon = LguContractObjectiveLines.Exorcism(true, "aZazEl", false, 2, 4, false);
        var knownSerial = LguContractObjectiveLines.Defusal(true, "7f3a", "DETONATION \u00B7 04:12", false, 1, 4, false);
        return StatusReadsAs(knownDemon[1], "DEMON \u00B7 AZAZEL", false)
            && StatusReadsAs(knownSerial[1], "SERIAL \u00B7 7F3A", false)
            && StatusReadsAs(knownSerial[2], "DETONATION \u00B7 04:12", false);
    }

    private static bool HasOnlyLethalFailure(IReadOnlyList<MoonContractObjective> rows, int failedIndex)
    {
        for (int i = 0; i < rows.Count; i++)
        {
            bool failed = i == failedIndex;
            if (rows[i].IsFailed != failed || rows[i].Lethal != failed || (failed && rows[i].IsComplete))
                return false;
        }

        return true;
    }

    internal static void Run(Action<bool, string> check)
    {
        var data = LguContractObjectiveLines.DataRetrieval(located: true, recovered: true);
        var extermination = LguContractObjectiveLines.Extermination(located: true, killed: 3, total: 5, destroyed: false);
        var extraction = LguContractObjectiveLines.Extraction(located: true, healed: true, delivered: false);
        var exorcism = LguContractObjectiveLines.Exorcism(located: true, demonName: "aZazEl", ritualComplete: false, placed: 2, total: 4, failed: false);
        var defusal = LguContractObjectiveLines.Defusal(located: true, deviceSerial: "7f3a", detonationText: "DETONATION \u00B7 04:12", wiresComplete: false, cut: 1, total: 4, detonated: false);

        // #1614 mutation: re-embed $"Exterminate the hoarding bugs ({killed}/{total})" in the builder.
        check(CountersAppearOnce(data) && CountersAppearOnce(extermination, "3/5")
                && CountersAppearOnce(extraction) && CountersAppearOnce(exorcism, "2/4")
                && CountersAppearOnce(defusal, "1/4")
                && CountersAppearOnce(LguContractObjectiveLines.Extermination(true, 3, 5, true), "5/5")
                && CountersAppearOnce(LguContractObjectiveLines.Extermination(true, 7, 5, false), "5/5"),
            "LGU counters: counted text stays counter-free and the formatter appends exactly one progress fraction");

        const MoonContractObjectiveKind action = MoonContractObjectiveKind.Action;
        const MoonContractObjectiveKind status = MoonContractObjectiveKind.Status;
        check(HasOrder(data, ("lgu.data.locate", action), ("lgu.data.recover", action))
                && HasOrder(extermination, ("lgu.extermination.locate", action), ("lgu.extermination.cull", action), ("lgu.extermination.destroy", action))
                && HasOrder(extraction, ("lgu.extraction.locate", action), ("lgu.extraction.treat", action), ("lgu.extraction.carry", action))
                && HasOrder(exorcism, ("lgu.exorcism.locate", action), ("lgu.exorcism.demon", status), ("lgu.exorcism.ritual", action))
                && HasOrder(defusal, ("lgu.defusal.locate", action), ("lgu.defusal.serial", status), ("lgu.defusal.timer", status), ("lgu.defusal.wires", action)),
            "LGU identity: locate rows lead unchanged keys and action/status order");

        check(StatusIdentifiersFollowOutcome(),
            "LGU status: missing identifiers use placeholders, known identifiers uppercase and outcomes settle status rows");

        check(HasOnlyLethalFailure(LguContractObjectiveLines.Exorcism(true, "aZazEl", false, 2, 4, true), 2)
                && HasOnlyLethalFailure(LguContractObjectiveLines.Defusal(true, "7f3a", "DETONATION \u00B7 DEVICE LOST", false, 1, 4, true), 3)
                && HasOnlyLethalFailure(exorcism, -1) && HasOnlyLethalFailure(defusal, -1),
            "LGU failure: ritual mistakes and detonations fail only their lethal action row");
    }
}
