using System;
using Y4NGZCompany.Contracts.WasteDisposal;
using static Checks;

internal static class Program
{
    private static int Main()
    {
        try
        {
            Duration(173, 0.6f, 103.8f);
            Duration(173, 1.25f, 216.25f);
            Duration(0, 1.25f, 0f);
            Duration(-173, 1.25f, 0f);
            foreach (float invalid in new[] { 0f, -1f, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
                Duration(173, invalid, 103.8f);
            Duration(int.MaxValue, float.MaxValue, float.MaxValue);

            var feed = new IncineratorDoorTransition();
            var ash = new IncineratorDoorTransition();
            Check(!feed.ChangeTo(true), "Initial open feed must be silent");
            Check(!ash.ChangeTo(false), "Initial closed ash must be silent");
            Check(!feed.ChangeTo(true), "Repeated replicated state must be silent");
            Check(feed.ChangeTo(false), "Feed closure must produce one cue");
            Check(!feed.ChangeTo(false), "Repeated feed closure must be silent");
            Check(ash.ChangeTo(true), "Completion opens ash with one cue");
            Check(!ash.ChangeTo(true), "Repeated completion must be silent");
            Check(ash.ChangeTo(false), "Reset closes ash with one cue");
            Check(feed.ChangeTo(true), "Feed reopening must produce one cue");
            var lateJoinAsh = new IncineratorDoorTransition();
            Check(!lateJoinAsh.ChangeTo(true), "Joining a completed furnace must not play historical cue");
            Console.WriteLine("PASS WasteDisposal: 10 duration cases; 10 replicated door-transition assertions");
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception.Message);
            return 1;
        }
    }

    private static void Duration(int value, float rate, float expected)
    {
        float actual = WasteDisposalIncineratorRules.CalculateBurnDurationSeconds(value, rate);
        Check(Math.Abs(actual - expected) <= Math.Max(0.0001f, Math.Abs(expected) * 0.000001f),
            $"Value {value}, rate {rate}: expected {expected}s, got {actual}s");
    }
}
