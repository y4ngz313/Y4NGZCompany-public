using System;
using System.Linq;
using Y4NGZCompany.ShipSystems.Surveillance;

internal static class ExposureChecks
{
    internal static void Run()
    {
        var state = new CctvExposure();
        state.Measure(Enumerable.Repeat(0.01f, 240).Concat(Enumerable.Repeat(16f, 16)).ToArray());
        Check(state.LowLight && state.Meter < 0.012f, "A small bright lamp must not disable night vision in a dark room");
        state.Measure(Enumerable.Repeat(0.06f, 256).ToArray());
        Check(state.LowLight, "The switching deadband must retain night mode");
        for (int i = 0; i < 120; i++) state.Tick(1f / 60f, 4, true, true, true);
        Check(state.NightBlend > 0.99f && state.Gain <= 4, "Night mode must settle without exceeding gain ceiling");
        state.Measure(Enumerable.Repeat(0.2f, 256).ToArray());
        Check(!state.LowLight, "A lit room must exit night vision");
        float before = state.NightBlend;
        state.Tick(1f / 60f, 4, true, true, true);
        Check(state.NightBlend < before && state.NightBlend > 0.9f, "Mode changes must fade rather than flash");
        state.Measure(Enumerable.Repeat(0.06f, 256).ToArray());
        Check(!state.LowLight, "Deadband must retain daylight too");
        state.Measure(new float[256]);
        for (int i = 0; i < 300; i++) state.Tick(1f / 60f, 4, true, true, true);
        Check(float.IsFinite(state.Gain) && state.Gain <= 4, "Black input must not create unbounded exposure");
        var fresh = new CctvExposure();
        Check(fresh.Gain == 1 && fresh.NightBlend == 0, "New cameras start without the previous camera's exposure");
        fresh.Tick(0.1f, 4, true, false, false);
        Check(fresh.NightBlend > 0 && fresh.Gain > 1, "Manual night vision works without a meter");
        for (int i = 0; i < 300; i++) fresh.Tick(1f / 60f, 4, false, false, false);
        Check(fresh.NightBlend < 0.001f && Math.Abs(fresh.Gain - 1) < 0.001f, "Disabled mode returns to neutral");
        Console.WriteLine("CCTV exposure checks passed.");
    }
    private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
}
