using System;
using System.Collections.Generic;
using Y4NGZCompany.Contracts._Shared;

// The stock rows past vanilla's four (MoreCompany's on-screen slots 4-7) under the report sequence: hidden from its first
// step, extra row k shown with player row k on that row's beat (at once when the clock has already passed it), every
// one shown again at the end, and no cue, cell beat or footer moved. With four rows no stock row is touched.
internal static partial class RoundEndSourceChecks
{
    private static void RunStockRowChecks(Action<bool, string> check, SequenceHost fullReport)
    {
        foreach (int extra in new[] { 1, 2, 4 })
            StockRowsShowOnTheirSlotBeats(check, fullReport, extra);
        PassedStockRowBeatsShowAtOnce(check);
        FourRowsTouchNoStockRow(check);
    }

    private static void StockRowsShowOnTheirSlotBeats(Action<bool, string> check, SequenceHost fullReport, int extra)
    {
        using var fixture = new SequenceFixture();
        var host = new SequenceHost(fixture.Trace);
        var rows = new StockRowRecorder(host, extra);
        using var sequence = fixture.Sequence(host, rows);
        sequence.Drain();
        string rowCount = $"{4 + extra} rows";

        check(rows.Hides.Count == 1 && WithinFrames(rows.Hides[0].Realtime, Frame, 0) && rows.HiddenBeforeEveryShow(),
            $"SR1 ({rowCount}): every stock row past the fourth must hide once, in the sequence's first frame, before any row shows.");

        bool onBeats = true;
        string shown = string.Empty;
        for (int k = 0; k < extra; k++)
        {
            List<SequenceMark> shows = rows.Shows[k];
            onBeats &= shows.Count == 1 && OnBeat(shows[0].Clip, RowBeats[k]);
            shown += shows.Count == 1 ? $" {shows[0].Clip:0.0000}" : $" x{shows.Count}";
        }
        check(onBeats,
            $"SR2 ({rowCount}): extra row k must show once, on player row k's beat (0.5333, 1.85, 3.15, 4.4667 s of the clip), "
                + "never before it; got" + shown + ".");

        check(rows.ShowAlls.Count == 1 && rows.ShowAlls[0].Order > rows.LastShowOrder()
                && rows.ShowAlls[0].Clip >= BodyFadeEnd - ClockSlack && rows.AllVisible(),
            $"SR3 ({rowCount}): every stock row must show again once the sequence ends, after the body fade.");

        check(SameBeats(fullReport.Trace.Beats, fixture.Trace.Beats) && SameSchedule(fullReport, host)
                && HandsOffAfterTheBodyFade(host) && host.Opens == 1,
            $"SR4 ({rowCount}): the stock rows must play silently and leave every cell beat, cue, the footer and the hand-off where they were.");
    }

    // The report reaches its first readable frame with the clip at 3.6 s: the rows of the three passed beats show in
    // that frame, the fourth on its own beat.
    private static void PassedStockRowBeatsShowAtOnce(Action<bool, string> check)
    {
        const float StartClip = 3.6f;
        using var fixture = new SequenceFixture();
        var host = new SequenceHost(fixture.Trace, startClip: StartClip);
        var rows = new StockRowRecorder(host, 4);
        using var sequence = fixture.Sequence(host, rows);
        sequence.Drain();

        bool atOnce = true;
        for (int k = 0; k < 3; k++)
            atOnce &= rows.Shows[k].Count == 1 && OnBeat(rows.Shows[k][0].Clip, StartClip);
        check(atOnce && rows.Shows[3].Count == 1 && OnBeat(rows.Shows[3][0].Clip, RowBeats[3]) && rows.AllVisible(),
            "SR5: a late report must show the stock rows whose beat has passed in its first readable frame (3.6 s) "
                + "and the fourth on its own beat (4.4667 s).");
    }

    private static void FourRowsTouchNoStockRow(Action<bool, string> check)
    {
        using var fixture = new SequenceFixture();
        var host = new SequenceHost(fixture.Trace);
        var rows = new StockRowRecorder(host, 0);
        using var sequence = fixture.Sequence(host, rows);
        sequence.Drain();

        check(rows.Calls == 0 && HandsOffAfterTheBodyFade(host),
            "SR6: a report with no stock row past the fourth must never hide or show one.");
    }

    // What the sequence asks of the stock rows, stamped with the fake game's clip and realtime, and each row as the
    // game would show it now.
    private sealed class StockRowRecorder : IPerformanceReportStockRows
    {
        private readonly SequenceHost _host;
        private readonly bool[] _visible;
        internal readonly List<SequenceMark> Hides = new List<SequenceMark>();
        internal readonly List<SequenceMark> ShowAlls = new List<SequenceMark>();
        internal readonly List<SequenceMark>[] Shows;
        internal int Calls;

        internal StockRowRecorder(SequenceHost host, int count)
        {
            _host = host;
            Count = count;
            _visible = new bool[count];
            Shows = new List<SequenceMark>[count];
            for (int i = 0; i < count; i++)
            {
                _visible[i] = true;
                Shows[i] = new List<SequenceMark>();
            }
        }

        public int Count { get; }

        public void HideAll()
        {
            Calls++;
            Hides.Add(Mark());
            Array.Fill(_visible, false);
        }

        public void Show(int index)
        {
            Calls++;
            Shows[index].Add(Mark());
            _visible[index] = true;
        }

        public void ShowAll()
        {
            Calls++;
            ShowAlls.Add(Mark());
            Array.Fill(_visible, true);
        }

        internal bool AllVisible() => Array.TrueForAll(_visible, visible => visible);

        internal bool HiddenBeforeEveryShow()
        {
            foreach (List<SequenceMark> shows in Shows)
            {
                if (shows.Count > 0 && shows[0].Order < Hides[0].Order)
                    return false;
            }
            return true;
        }

        internal int LastShowOrder()
        {
            int last = -1;
            foreach (List<SequenceMark> shows in Shows)
            {
                foreach (SequenceMark show in shows)
                    last = Math.Max(last, show.Order);
            }
            return last;
        }

        private SequenceMark Mark() => new SequenceMark(_host.Trace.NextOrder(), _host.TriggeredClip, _host.Realtime);
    }
}
