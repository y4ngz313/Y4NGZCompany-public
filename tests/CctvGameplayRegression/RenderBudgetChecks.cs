using System;
using System.Collections.Generic;
using Y4NGZCompany.ShipSystems.Surveillance;
using static Checks;

/// <summary>
/// #1433: the unfocused manual-render budget. CctvRenderQueue is the request state and
/// per-frame selection behind CctvRenderScheduler.Pump, compiled directly into this suite and
/// driven with a simulated clock. Each simulated frame mirrors Pump: producers request, then
/// SelectForFrame/Complete repeat until a callback renders or nothing is eligible.
/// </summary>
internal static class RenderBudgetChecks
{
    private const int ClientCount = 3;
    private const int Left = (int)CctvRenderClient.LeftCompositor;
    private const int Right = (int)CctvRenderClient.RightCompositor;
    // A 60 fps frame rounded to a binary fraction (1093/65536 s, 59.96 fps): every timestamp
    // and difference below is exact in float, so the rows test the policy, not rounding at the
    // 1/30 s, 1/24 s and 0.25 s edges.
    private const float FrameSeconds = 1093f / 65536f;
    // About 30 s into the session, so "fresh" never means "time zero".
    private const int StartFrame = 1800;
    private const int TenSeconds = 600;
    private const float UnmannedHz = 3f;
    private const float GapTolerance = 1e-4f;

    internal static void Run()
    {
        float unfocused = CctvRenderQueue.ResolveUnfocusedFloorSeconds(focused: false, UnmannedHz);
        float focused = CctvRenderQueue.ResolveUnfocusedFloorSeconds(focused: true, UnmannedHz);

        // UNFOCUSED_BUDGET: both compositors dirty every frame. Together they get the
        // Unmanned Idle Render Hz, not that rate each, and share it.
        var budget = new Sim();
        for (int frame = StartFrame; frame < StartFrame + TenSeconds; frame++)
        {
            budget.Queue.Request(Left, 0.5f, bypassCadence: true);
            budget.Queue.Request(Right, 1f, bypassCadence: true);
            budget.Pump(frame, unfocused);
        }
        Check(budget.Total <= 31 && budget.MinGap >= unfocused - GapTolerance && budget.MaxRendersInFrame <= 1,
            "UNFOCUSED_BUDGET: unfocused, compositor renders must share the Unmanned Idle Hz budget " +
            $"(renders={budget.Total} minGap={budget.MinGap:0.0000}s maxPerFrame={budget.MaxRendersInFrame})");
        Check(budget.Renders[Left] >= 10 && budget.Renders[Right] >= 10,
            "UNFOCUSED_BUDGET: unfocused, both compositors must keep rendering inside the shared budget " +
            $"(left={budget.Renders[Left]} right={budget.Renders[Right]})");

        // UNFOCUSED_PER_CLIENT: a single dirty compositor is held to the same floor.
        var single = new Sim();
        for (int frame = StartFrame; frame < StartFrame + TenSeconds; frame++)
        {
            single.Queue.Request(Left, 0.5f, bypassCadence: true);
            single.Pump(frame, unfocused);
        }
        Check(single.Total <= 31 && single.MinGap >= unfocused - GapTolerance,
            "UNFOCUSED_PER_CLIENT: unfocused, a dirty bypass must not render faster than the Unmanned Idle Hz " +
            $"(renders={single.Total} minGap={single.MinGap:0.0000}s)");

        // UNFOCUSED_WAITING_CLIENT_FIRST: Left renders at once and stays dirty; Right asks once
        // 0.2 s later. When the shared floor passes, Right has waited longer and is served
        // first: the floor also applies per client, so Left is not eligible again before then.
        var waiting = new Sim();
        float rightAt = Sim.Now(StartFrame) + 0.2f;
        bool rightRequested = false;
        int floorFrame = -1;
        for (int frame = StartFrame; frame < StartFrame + 60; frame++)
        {
            if (floorFrame < 0 && Sim.Now(frame) - Sim.Now(StartFrame) >= unfocused)
                floorFrame = frame;
            waiting.Queue.Request(Left, 0.5f, bypassCadence: true);
            if (!rightRequested && Sim.Now(frame) >= rightAt)
            {
                waiting.Queue.Request(Right, 1f, bypassCadence: true);
                rightRequested = true;
            }
            waiting.Pump(frame, unfocused);
        }
        int nextLeft = waiting.FirstRenderAfter(Left, StartFrame);
        int nextRight = waiting.FirstRenderAfter(Right, StartFrame);
        Check(waiting.RenderedAt(Left, StartFrame) && nextRight == floorFrame && (nextLeft < 0 || nextLeft > nextRight),
            "UNFOCUSED_WAITING_CLIENT_FIRST: unfocused: a client that just rendered must not jump ahead of one already waiting (per-client floor) " +
            $"(floorFrame={floorFrame} nextLeft={nextLeft} nextRight={nextRight})");

        // UNFOCUSED_FROZEN: 0 Hz freezes the feed, but labels and state still repaint at 1 Hz.
        float frozen = CctvRenderQueue.ResolveUnfocusedFloorSeconds(focused: false, unmannedIdleHz: 0f);
        var storm = new Sim();
        for (int frame = StartFrame; frame < StartFrame + TenSeconds; frame++)
        {
            storm.Queue.Request(Left, 0.5f, bypassCadence: true);
            storm.Queue.Request(Right, 1f, bypassCadence: true);
            storm.Pump(frame, frozen);
        }
        Check(storm.Total >= 1 && storm.Total <= 11,
            $"UNFOCUSED_FROZEN: unfocused at 0 Hz, manual renders must stay at or below 1 Hz (renders={storm.Total})");

        // FOCUSED_UNCHANGED: in focus the #1219 cadences and the 1/30 s bypass floor apply.
        var seated = new Sim();
        for (int frame = StartFrame; frame < StartFrame + TenSeconds; frame++)
        {
            seated.Queue.Request(Left, 1f / 24f, bypassCadence: false);
            seated.Queue.Request(Right, 0.25f, bypassCadence: false);
            seated.Pump(frame, focused);
        }
        Check(seated.Renders[Left] >= 190 && seated.Renders[Right] >= 38,
            "FOCUSED_UNCHANGED: in focus, compositor cadences must not be capped by the unmanned budget " +
            $"(left={seated.Renders[Left]} right={seated.Renders[Right]})");

        var seatedStorm = new Sim();
        for (int frame = StartFrame; frame < StartFrame + TenSeconds; frame++)
        {
            seatedStorm.Queue.Request(Left, 1f / 24f, bypassCadence: true);
            seatedStorm.Pump(frame, focused);
        }
        Check(seatedStorm.Renders[Left] >= 280 && seatedStorm.MinGap >= CctvRenderQueue.DirtyBypassMinIntervalSeconds - GapTolerance,
            "FOCUSED_UNCHANGED: in focus, a dirty bypass must render at the 1/30 s floor " +
            $"(left={seatedStorm.Renders[Left]} minGap={seatedStorm.MinGap:0.0000}s)");

        // FOCUS_ENTRY_NEXT_FRAME: sitting down must not wait out the unmanned floor.
        var entry = new Sim();
        float entryAt = Sim.Now(StartFrame) + 0.05f;
        int focusFrame = -1;
        for (int frame = StartFrame; frame < StartFrame + 30; frame++)
        {
            bool seatedNow = Sim.Now(frame) >= entryAt;
            if (seatedNow && focusFrame < 0)
                focusFrame = frame;
            entry.Queue.Request(Left, seatedNow ? 1f / 24f : 0.5f, bypassCadence: false);
            entry.Pump(frame, seatedNow ? focused : unfocused);
        }
        int firstFocusedRender = entry.FirstRenderAfter(Left, StartFrame);
        Check(entry.RenderedAt(Left, StartFrame) && firstFocusedRender == focusFrame,
            "FOCUS_ENTRY_NEXT_FRAME: entering focus must render the compositor on the first focused frame, not after the unmanned floor " +
            $"(focusFrame={focusFrame} firstRenderAfterStart={firstFocusedRender})");

        // FIRST_VISIBLE_IMMEDIATE: a fresh queue serves the first unfocused request at once.
        var fresh = new Sim();
        fresh.Queue.Request(Left, 0.5f, bypassCadence: true);
        fresh.Pump(StartFrame, unfocused);
        Check(fresh.RenderedAt(Left, StartFrame),
            "FIRST_VISIBLE_IMMEDIATE: the first unfocused compositor request must render on its first frame");

        // FALSE_CALLBACK_DOES_NOT_SPEND: a callback with nothing to draw hands the frame on.
        var handOff = new Sim();
        handOff.Refuse(Left);
        handOff.Queue.Request(Left, 0f, bypassCadence: false);
        handOff.Queue.Request(Right, 0f, bypassCadence: false);
        handOff.Pump(StartFrame, focused);
        Check(handOff.RenderedAt(Right, StartFrame) && handOff.Renders[Left] == 0 && !handOff.Queue.IsPending(Left),
            "FALSE_CALLBACK_DOES_NOT_SPEND: in focus, a callback that rendered nothing must hand the frame to the next eligible client");

        var unfocusedHandOff = new Sim();
        unfocusedHandOff.Refuse(Left);
        unfocusedHandOff.Queue.Request(Left, 0f, bypassCadence: true);
        unfocusedHandOff.Queue.Request(Right, 0f, bypassCadence: true);
        unfocusedHandOff.Pump(StartFrame, unfocused);
        Check(unfocusedHandOff.RenderedAt(Right, StartFrame),
            "FALSE_CALLBACK_DOES_NOT_SPEND: unfocused, a callback that rendered nothing must hand the frame to the next eligible client");

        var unfocusedNoBudget = new Sim();
        unfocusedNoBudget.Refuse(Left);
        unfocusedNoBudget.Queue.Request(Left, 0f, bypassCadence: true);
        unfocusedNoBudget.Pump(StartFrame, unfocused);
        unfocusedNoBudget.Queue.Request(Right, 0f, bypassCadence: true);
        unfocusedNoBudget.Pump(StartFrame + 1, unfocused);
        Check(unfocusedNoBudget.Total == 1 && unfocusedNoBudget.RenderedAt(Right, StartFrame + 1),
            "FALSE_CALLBACK_DOES_NOT_SPEND: unfocused, a callback that rendered nothing must not consume the shared budget");

        Console.WriteLine("CCTV render budget checks passed.");
    }

    private sealed class Sim
    {
        private readonly bool[] _refuses = new bool[ClientCount];
        private readonly List<int>[] _frames =
        {
            new List<int>(), new List<int>(), new List<int>(),
        };
        private float _lastRenderAt = float.NegativeInfinity;

        internal readonly CctvRenderQueue Queue = new CctvRenderQueue(ClientCount);
        internal readonly int[] Renders = new int[ClientCount];
        internal int Total;
        internal int MaxRendersInFrame;
        internal float MinGap = float.PositiveInfinity;

        internal static float Now(int frame) => frame * FrameSeconds;

        internal void Refuse(int client) => _refuses[client] = true;

        internal bool RenderedAt(int client, int frame) => _frames[client].Contains(frame);

        internal int FirstRenderAfter(int client, int frame)
        {
            foreach (int rendered in _frames[client])
            {
                if (rendered > frame)
                    return rendered;
            }
            return -1;
        }

        /// <summary>
        /// CctvRenderScheduler.Pump for one frame. With a floor, one more selection is tried
        /// after a render: the shared budget must refuse it, which is what keeps the queue at
        /// one unfocused render per frame on its own.
        /// </summary>
        internal void Pump(int frame, float floorSeconds)
        {
            float now = Now(frame);
            int rendersThisFrame = 0;
            for (int attempt = 0; attempt < ClientCount; attempt++)
            {
                int chosen = Queue.SelectForFrame(now, frame, floorSeconds);
                if (chosen < 0)
                    break;
                bool rendered = !_refuses[chosen];
                Queue.Complete(chosen, now, rendered);
                if (!rendered)
                    continue;
                Record(chosen, frame, now);
                rendersThisFrame++;
                break;
            }

            if (rendersThisFrame > 0 && floorSeconds > 0f)
            {
                int extra = Queue.SelectForFrame(now, frame, floorSeconds);
                if (extra >= 0)
                {
                    Queue.Complete(extra, now, rendered: true);
                    Record(extra, frame, now);
                    rendersThisFrame++;
                }
            }

            if (rendersThisFrame > MaxRendersInFrame)
                MaxRendersInFrame = rendersThisFrame;
        }

        private void Record(int client, int frame, float now)
        {
            float gap = now - _lastRenderAt;
            if (gap < MinGap)
                MinGap = gap;
            _lastRenderAt = now;
            _frames[client].Add(frame);
            Renders[client]++;
            Total++;
        }
    }
}
