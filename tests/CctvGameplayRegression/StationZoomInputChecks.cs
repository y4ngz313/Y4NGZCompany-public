using System;
using Y4NGZCompany.ShipSystems.Surveillance;
using static Checks;

// The operator's Zoom In and Zoom Out rows. These rows run the production step math (StationZoomInput,
// linked from src, see the csproj) that MonitorFocus feeds from the two rows each frame.
internal static class StationZoomInputChecks
{
    private const float Tolerance = 1e-3f;
    private const float Frame60 = 1f / 60f;

    internal static void Run()
    {
        RunWheelRows();
        RunHeldKeyRows();
        RunBothRowsRows();
        RunRebindLatchRows();
        RunWheelPathRows();
        Console.WriteLine("CCTV station zoom input checks passed.");
    }

    // One notch is one step: one radar AdjustZoom unit, 0.10 of a camera's zoom. A wheel row adds a step on
    // each frame it reads pressed, whatever the frame time.
    private static void RunWheelRows()
    {
        var state = default(StationZoomState);
        float step = ZoomIn(ref state, pressed: true, wheel: true, Frame60);
        Check(step == 1f, "One wheel-up frame must be one radar step, got " + step);
        Check(Math.Abs(step * StationZoomInput.CameraStep - 0.10f) < Tolerance, "One wheel-up frame must move a camera's zoom by 0.10");
        float down = StationZoomInput.Steps(ref state, false, false, true, true, false, Frame60);
        Check(down == -1f, "One wheel-down frame must be one step out, got " + down);

        float total = ZoomIn(ref state, true, true, 0.001f) + ZoomIn(ref state, true, true, 0.5f) + ZoomIn(ref state, true, true, Frame60);
        Check(total == 3f, "Three pressed wheel frames must give three steps at any frame time, got " + total);
        Check(ZoomIn(ref state, false, true, Frame60) == 0f, "A frame without a notch must not zoom");
    }

    // A key or mouse button row adds 8 steps per second while held, at any frame rate.
    private static void RunHeldKeyRows()
    {
        float at30 = HeldForOneSecond(30);
        float at144 = HeldForOneSecond(144);
        Check(Math.Abs(at30 - StationZoomInput.HeldStepsPerSecond) < Tolerance, "A key held one second at 30 fps must give 8 steps, got " + at30);
        Check(Math.Abs(at144 - StationZoomInput.HeldStepsPerSecond) < Tolerance, "A key held one second at 144 fps must give 8 steps, got " + at144);

        var state = default(StationZoomState);
        float outStep = StationZoomInput.Steps(ref state, false, false, true, false, false, Frame60);
        Check(Math.Abs(outStep + StationZoomInput.HeldStepsPerSecond * Frame60) < Tolerance, "A held Zoom Out key must zoom out at the same rate, got " + outStep);
    }

    private static void RunBothRowsRows()
    {
        var state = default(StationZoomState);
        Check(StationZoomInput.Steps(ref state, true, false, true, false, false, Frame60) == 0f, "Both keys held must not zoom");
        Check(StationZoomInput.Steps(ref state, true, true, true, true, false, Frame60) == 0f, "Both wheel directions in one frame must not zoom");
        Check(StationZoomInput.Steps(ref state, true, true, true, false, false, Frame60) == 0f, "A wheel notch with the other row's key held must not zoom");
    }

    // A row held through a binding change adds nothing until it is released once.
    private static void RunRebindLatchRows()
    {
        var state = default(StationZoomState);
        Check(ZoomIn(ref state, true, false, Frame60) > 0f, "Precondition: a held Zoom In key zooms");
        Check(StationZoomInput.Steps(ref state, true, false, false, false, true, Frame60) == 0f && state.InLatched,
            "A binding change while Zoom In is held must stop its zoom");
        for (int frame = 0; frame < 10; frame++)
            Check(ZoomIn(ref state, true, false, Frame60) == 0f, "Zoom In held through a binding change must stay still until released");
        Check(ZoomIn(ref state, false, false, Frame60) == 0f && !state.InLatched, "Releasing Zoom In must clear its latch");
        Check(Math.Abs(ZoomIn(ref state, true, false, Frame60) - StationZoomInput.HeldStepsPerSecond * Frame60) < Tolerance,
            "Zoom In pressed again after the release must zoom");

        state = default;
        Check(StationZoomInput.Steps(ref state, false, false, false, false, true, Frame60) == 0f && !state.InLatched && !state.OutLatched,
            "A binding change with nothing held must latch nothing");
        Check(ZoomIn(ref state, true, true, Frame60) == 1f, "A wheel notch after a binding change made with nothing held must zoom");

        state = default;
        StationZoomInput.Steps(ref state, false, false, true, false, true, Frame60);
        Check(state.OutLatched && !state.InLatched, "A binding change must latch only the row held through it");
        float step = StationZoomInput.Steps(ref state, true, false, true, false, false, Frame60);
        Check(Math.Abs(step - StationZoomInput.HeldStepsPerSecond * Frame60) < Tolerance,
            "A latched Zoom Out must not cancel a fresh Zoom In, got " + step);
    }

    private static void RunWheelPathRows()
    {
        Check(StationZoomInput.IsWheelPath("<Mouse>/scroll/up"), "<Mouse>/scroll/up is a wheel direction");
        Check(StationZoomInput.IsWheelPath("<Mouse>/scroll/down"), "<Mouse>/scroll/down is a wheel direction");
        Check(StationZoomInput.IsWheelPath("<mouse>/Scroll/Up"), "Input System paths compare without case");
        Check(!StationZoomInput.IsWheelPath("<Keyboard>/equals"), "A keyboard key is not a wheel direction");
        Check(!StationZoomInput.IsWheelPath("<Mouse>/leftButton"), "A mouse button is not a wheel direction");
        Check(!StationZoomInput.IsWheelPath(null), "An unbound row is not a wheel direction");
    }

    private static float ZoomIn(ref StationZoomState state, bool pressed, bool wheel, float deltaTime) =>
        StationZoomInput.Steps(ref state, pressed, wheel, false, false, false, deltaTime);

    private static float HeldForOneSecond(int fps)
    {
        var state = default(StationZoomState);
        float total = 0f;
        for (int frame = 0; frame < fps; frame++)
            total += ZoomIn(ref state, true, false, 1f / fps);
        return total;
    }
}
