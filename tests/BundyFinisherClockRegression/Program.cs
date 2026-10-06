using System;
using Y4NGZCompany.Escalations.Bundy;
class Program
{
    static int checks;
    static void Near(double value, double expected, string label)
    {
        if (Math.Abs(value - expected) > 0.00001) throw new Exception(label + ": " + value + " != " + expected);
        checks++;
    }
    static void Main()
    {
        foreach (double duration in new[] { 5.0, 100.0 / 30, 140.0 / 30 })
        foreach (double latency in new[] { 0.08, 0.25, 1.2 })
        foreach (double dt in new[] { 1.0 / 30, 1.0 / 60, 1.0 / 144 })
        {
            double sample = BundyFinisherClock.NormalizedSample(1000 + latency + dt * 10, 1000, duration);
            Near(sample * duration, latency + dt * 10, "remote rendered time catches up");
        }
        Near(BundyFinisherClock.NormalizedSample(9, 10, 5), 0, "future start");
        Near(BundyFinisherClock.NormalizedSample(10, 10, 5), 0, "first frame");
        Near(BundyFinisherClock.NormalizedSample(1000, 10, 5), 0.999999, "late packet clamps at end");
        Near(BundyFinisherClock.NormalizedSample(12, 10, 0), 0, "zero duration");
        Near(BundyFinisherClock.NormalizedSample(double.NaN, 10, 5), 0, "invalid clock");
        Near(BundyFinisherClock.NormalizedSample(12, double.PositiveInfinity, 5), 0, "invalid start");
        Near(BundyFinisherClock.NormalizedSample(12, 10, 5), 0.4, "absolute elapsed time");
        Near(BundyFinisherClock.NormalizedSample(12, 10, 5), 0.4, "repeat sample is stable");
        Console.WriteLine("Bundy finisher clock: " + checks + " checks passed.");
    }
}
