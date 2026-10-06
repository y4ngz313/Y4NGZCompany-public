using System.Diagnostics;
using UnityEngine;

// Paces the batch-mode play loop to a fixed frame rate, the way vsync/targetFrameRate paces the game, so
// "frames" in the report cover the wall time they would at that rate. It runs after every other LateUpdate
// and waits outside every instrumented CCTV method, so it never adds to a CCTV bucket.
[DefaultExecutionOrder(32000)]
public class CctvSpawnFramePacer : MonoBehaviour
{
    internal static double FramePeriodMilliseconds = 1000.0 / 60.0;
    readonly Stopwatch _clock = Stopwatch.StartNew();
    double _lastFrameEnd;

    void LateUpdate()
    {
        double target = _lastFrameEnd + FramePeriodMilliseconds;
        double now = _clock.Elapsed.TotalMilliseconds;
        while (now < target)
        {
            if (target - now > 2.0) System.Threading.Thread.Sleep(1);
            now = _clock.Elapsed.TotalMilliseconds;
        }
        _lastFrameEnd = now;
    }
}
