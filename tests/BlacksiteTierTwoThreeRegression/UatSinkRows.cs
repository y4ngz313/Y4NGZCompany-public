using System.Globalization;
using Y4NGZCompany.Escalations.BlacksiteRetrieval;

/// <summary>
/// #1433 S2: the [UAT] sink's rules. The hitch tracer holds every [UAT] line and writes them
/// under a per-frame budget (time and line count, whichever comes first, never less than one held
/// line), oldest first; a full buffer drops its oldest line and says so in one dropped= line, and
/// the tracer's retirement writes everything left with no budget.
/// </summary>
static class UatSinkRows
{
    // One fake clock tick is a tenth of a millisecond, so the 0.5 ms budget is 5 ticks.
    private const long TicksPerMillisecond = 10;
    private static readonly long Budget = (long)(BlacksiteHitchLedger.UatFlushBudgetMilliseconds * TicksPerMillisecond);

    internal static void Run(Action<bool, string> check)
    {
        // The [UAT] text formats t= with the current culture, as it always has; the rows pin the
        // exact text under the invariant one.
        CultureInfo previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        try
        {
            FlushKeepsToTheBudget(check);
            FlushWritesOldestFirst(check);
            OverflowDropsTheOldestAndSaysSo(check);
            FlushAllEmptiesTheSink(check);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>A writer that records each line and charges <paramref name="cost"/> ticks of the fake clock.</summary>
    private sealed class FakeLog
    {
        internal readonly List<string> Lines = new List<string>();
        internal long Now;
        private readonly long _cost;
        internal readonly Action<string> Write;
        internal readonly Func<long> Clock;

        internal FakeLog(long cost)
        {
            _cost = cost;
            Write = line => { Lines.Add(line); Now += _cost; };
            Clock = () => Now;
        }
    }

    private static BlacksiteUatSink Held(int capacity, int lines)
    {
        var sink = new BlacksiteUatSink(capacity);
        for (int i = 1; i <= lines; i++) sink.Add("Test", i, "line=" + i);
        return sink;
    }

    private static string Line(int i) => BlacksiteUatSink.Format("Test", i, "line=" + i);

    private static void FlushKeepsToTheBudget(Action<bool, string> check)
    {
        // 0.2 ms a write against 0.5 ms: the third write spends the budget.
        var log = new FakeLog(2);
        var sink = Held(BlacksiteHitchLedger.UatBufferCapacity, 10);
        int first = sink.Flush(log.Write, log.Clock, Budget, BlacksiteHitchLedger.UatFlushMaxLines, 20f);
        check(first == 3 && log.Lines.SequenceEqual(new[] { Line(1), Line(2), Line(3) }),
            $"UAT_SINK_BUDGET: a flush stops once its writes have spent the 0.5 ms budget (wrote {first}: {string.Join(" / ", log.Lines)})");
        log.Lines.Clear();
        int second = sink.Flush(log.Write, log.Clock, Budget, BlacksiteHitchLedger.UatFlushMaxLines, 20f);
        check(second == 3 && log.Lines.Count == 3 && log.Lines[0] == Line(4) && sink.Count == 4,
            $"UAT_SINK_BUDGET: the next flush continues at the first unwritten line (wrote {second}, first {(log.Lines.Count > 0 ? log.Lines[0] : "none")}, held {sink.Count})");

        // One write costs twice the budget: still one held line per flush, so a backlog drains.
        var slow = new FakeLog(2 * Budget);
        var backlog = Held(BlacksiteHitchLedger.UatBufferCapacity, 3);
        int a = backlog.Flush(slow.Write, slow.Clock, Budget, BlacksiteHitchLedger.UatFlushMaxLines, 20f);
        int b = backlog.Flush(slow.Write, slow.Clock, Budget, BlacksiteHitchLedger.UatFlushMaxLines, 20f);
        int c = backlog.Flush(slow.Write, slow.Clock, Budget, BlacksiteHitchLedger.UatFlushMaxLines, 20f);
        check(a == 1 && b == 1 && c == 1 && backlog.Count == 0,
            $"UAT_SINK_FLOOR: a write over the whole budget still writes one held line per flush ({a}, {b}, {c}; held {backlog.Count})");

        // The dropped= line alone spends the budget: one held line still follows it.
        var spent = new FakeLog(2 * Budget);
        var overflowed = Held(2, 3);
        int afterDrop = overflowed.Flush(spent.Write, spent.Clock, Budget, BlacksiteHitchLedger.UatFlushMaxLines, 20f);
        check(afterDrop == 2 && spent.Lines.Count == 2 && spent.Lines[1] == Line(2),
            $"UAT_SINK_FLOOR: a dropped= line that spends the budget is still followed by one held line (wrote {afterDrop}: {string.Join(" / ", spent.Lines)})");

        // Free writes: the line cap is what stops the flush.
        var free = new FakeLog(0);
        var many = Held(BlacksiteHitchLedger.UatBufferCapacity, BlacksiteHitchLedger.UatFlushMaxLines + 4);
        int capped = many.Flush(free.Write, free.Clock, Budget, BlacksiteHitchLedger.UatFlushMaxLines, 20f);
        check(capped == BlacksiteHitchLedger.UatFlushMaxLines && many.Count == 4,
            $"UAT_SINK_BUDGET: with free writes a flush stops at {BlacksiteHitchLedger.UatFlushMaxLines} lines (wrote {capped}, held {many.Count})");
    }

    private static void FlushWritesOldestFirst(Action<bool, string> check)
    {
        check(BlacksiteUatSink.Format("Motion", 12.5f, "member=2, stallOwner=none")
                == "[MoonContracts.Blacksite][UAT][Motion] t=12.50 member=2, stallOwner=none",
            "UAT_SINK_ORDER: a held line prints the sink's exact [UAT] text: " + BlacksiteUatSink.Format("Motion", 12.5f, "member=2, stallOwner=none"));

        var log = new FakeLog(2);
        var sink = new BlacksiteUatSink(BlacksiteHitchLedger.UatBufferCapacity);
        var expected = new List<string>();
        for (int i = 0; i < 7; i++)
        {
            string area = i % 2 == 0 ? "Motion" : "Gait";
            float time = 12.5f + i * 0.25f;
            sink.Add(area, time, "member=" + i);
            expected.Add(BlacksiteUatSink.Format(area, time, "member=" + i));
        }
        int flushes = 0;
        while (sink.Count > 0 && flushes < 10)
        {
            sink.Flush(log.Write, log.Clock, Budget, BlacksiteHitchLedger.UatFlushMaxLines, 99f);
            flushes++;
        }
        check(flushes == 3 && log.Lines.SequenceEqual(expected),
            $"UAT_SINK_ORDER: one frame's lines come out oldest first across budgeted flushes ({flushes} flushes: {string.Join(" / ", log.Lines)})");
        check(log.Lines[0] == "[MoonContracts.Blacksite][UAT][Motion] t=12.50 member=0",
            "UAT_SINK_ORDER: a written line carries the time it was produced, not the flush's: " + log.Lines[0]);
    }

    private static void OverflowDropsTheOldestAndSaysSo(Action<bool, string> check)
    {
        var log = new FakeLog(0);
        var sink = Held(4, 6);
        check(sink.Count == 4, $"UAT_SINK_OVERFLOW: a full sink holds its capacity ({sink.Count})");
        sink.Flush(log.Write, log.Clock, Budget, BlacksiteHitchLedger.UatFlushMaxLines, 7.25f);
        var expected = new[]
        {
            "[MoonContracts.Blacksite][UAT][Sink] t=7.25 dropped=2",
            Line(3), Line(4), Line(5), Line(6),
        };
        check(log.Lines.SequenceEqual(expected),
            "UAT_SINK_OVERFLOW: a full sink drops its oldest lines and the next flush says how many first: " + string.Join(" / ", log.Lines));

        log.Lines.Clear();
        sink.Add("Test", 8f, "line=8");
        sink.Flush(log.Write, log.Clock, Budget, BlacksiteHitchLedger.UatFlushMaxLines, 8.5f);
        check(log.Lines.Count == 1 && log.Lines[0] == Line(8),
            "UAT_SINK_OVERFLOW: a flush with no overflow since the last writes no dropped= line: " + string.Join(" / ", log.Lines));
    }

    private static void FlushAllEmptiesTheSink(Action<bool, string> check)
    {
        // Every write costs ten budgets: Flush would stop after one held line, FlushAll must not.
        var log = new FakeLog(10 * Budget);
        var sink = Held(4, 6);
        sink.FlushAll(log.Write, 9f);
        var expected = new[]
        {
            "[MoonContracts.Blacksite][UAT][Sink] t=9.00 dropped=2",
            Line(3), Line(4), Line(5), Line(6),
        };
        check(log.Lines.SequenceEqual(expected) && sink.Count == 0,
            $"UAT_SINK_FLUSH_ALL: retiring writes the dropped= line and every held line with no budget, and leaves nothing held (held {sink.Count}): {string.Join(" / ", log.Lines)}");
        log.Lines.Clear();
        int after = sink.Flush(log.Write, log.Clock, Budget, BlacksiteHitchLedger.UatFlushMaxLines, 9.5f);
        check(after == 0 && log.Lines.Count == 0,
            $"UAT_SINK_FLUSH_ALL: an emptied sink writes nothing on the next flush ({after})");
    }
}
