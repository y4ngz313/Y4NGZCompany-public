using System;
using System.Diagnostics;
using System.Globalization;
using UnityEngine;

namespace Y4NGZUI
{
    /// <summary>
    /// The Pilot's in-process cost timer for the helmet rig, the Immersive frame's placement, the compass strip, the
    /// frame's authored meshes (every <c>VisorFrameMesh</c> build, value and placement), the hotbar's strokes, the visor
    /// scan's two passes, the light (the light's overlay builds over the surfaces), the flicker (the hit flicker's step,
    /// and the flicker model's step with the members' alpha writes it causes), the Hairline scan (the Hairline scan
    /// prefab's frame work, whose bytes allocated per frame are summed too, <see cref="BeginAlloc"/> and <see cref="EndAlloc"/>)
    /// and the top line's glow (its strokes' and text bands' glow pass and the meshes' glow repaints, also counted inside the
    /// strip's and the meshes' builds).
    /// A part brackets its work with <see cref="Begin"/> and <see cref="End"/>; off a Pilot run
    /// (<see cref="VisorPostFxHost.PilotLines"/>) <see cref="Begin"/> returns 0 and both calls are one bool check, no
    /// timestamp. On a Pilot run each part's time is
    /// summed per frame, and every <see cref="WindowSeconds"/> of unscaled time one line gives each part's mean (total over
    /// the window's frames, a frame where the part did not run counting 0) and its worst single frame, in microseconds; how
    /// many frames showed the visor scan (<see cref="ScanShown"/>) and the most markers one drew; and the mean and longest
    /// frame time (unscaled, ms) over the frames that showed the scan and over the others.
    /// </summary>
    internal static class VisorFrameCost
    {
        internal const int Rig = 0;
        internal const int Place = 1;
        internal const int Strip = 2;
        internal const int StripMesh = 3;
        internal const int Mesh = 4;
        internal const int HotbarMesh = 5;
        internal const int Scan = 6;
        internal const int Light = 7;
        internal const int Flicker = 8;
        internal const int HairlineScan = 9;
        internal const int Glow = 10;

        private const int Parts = 11;
        private const float WindowSeconds = 5f;

        private static readonly double MicrosPerTick = 1000000.0 / Stopwatch.Frequency;
        private static readonly long[] Total = new long[Parts];
        private static readonly long[] Worst = new long[Parts];
        private static readonly long[] Current = new long[Parts];
        private static long _bytesTotal;
        private static long _bytesWorst;
        private static long _bytesCurrent;
        private static int _frame = -1;
        private static int _firstFrame;
        private static float _windowStart;
        private static int _rebuiltFrame = -1;
        private static int _rebuiltFrames;
        private static int _scanFrame = -1; // the last frame that showed the scan
        private static int _scanMarkers;
        private static int _scanFrames;
        private static int _otherFrames;
        private static double _scanMs;
        private static double _otherMs;
        private static float _scanLongest;
        private static float _otherLongest;

        /// <summary>A timestamp for <see cref="End"/>, or 0 when this is not a Pilot run.</summary>
        internal static long Begin() => VisorPostFxHost.PilotLines ? Stopwatch.GetTimestamp() : 0L;

        /// <summary>Adds the time since <paramref name="start"/> (from <see cref="Begin"/>) to <paramref name="part"/>'s frame.</summary>
        internal static void End(int part, long start)
        {
            if (start == 0L)
                return;

            long ticks = Stopwatch.GetTimestamp() - start;
            Roll();
            Current[part] += ticks;
        }

        /// <summary>The bytes this thread has allocated, for <see cref="EndAlloc"/>, or 0 when this is not a Pilot run.</summary>
        internal static long BeginAlloc() => VisorPostFxHost.PilotLines ? GC.GetAllocatedBytesForCurrentThread() : 0L;

        /// <summary>Adds the bytes allocated since <paramref name="start"/> (from <see cref="BeginAlloc"/>) to the frame's.</summary>
        internal static void EndAlloc(long start)
        {
            if (start == 0L)
                return;

            long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
            Roll();
            _bytesCurrent += bytes;
        }

        /// <summary>The strip's strokes were rebuilt this frame (counted once a frame).</summary>
        internal static void StripRebuilt()
        {
            if (!VisorPostFxHost.PilotLines)
                return;

            Roll();
            int frame = Time.frameCount;
            if (frame == _rebuiltFrame)
                return;

            _rebuiltFrame = frame;
            _rebuiltFrames++;
        }

        /// <summary>The visor scan showed this frame with <paramref name="markers"/> markers drawn.</summary>
        internal static void ScanShown(int markers)
        {
            if (!VisorPostFxHost.PilotLines)
                return;

            Roll();
            _scanFrame = Time.frameCount;
            if (markers > _scanMarkers)
                _scanMarkers = markers;
        }

        // On a new frame: the last frame's sums go into the window, and a full window prints and starts over.
        private static void Roll()
        {
            int frame = Time.frameCount;
            if (frame == _frame)
                return;

            for (int i = 0; i < Parts; i++)
            {
                Total[i] += Current[i];
                if (Current[i] > Worst[i])
                    Worst[i] = Current[i];
                Current[i] = 0L;
            }

            _bytesTotal += _bytesCurrent;
            if (_bytesCurrent > _bytesWorst)
                _bytesWorst = _bytesCurrent;
            _bytesCurrent = 0L;

            float now = Time.unscaledTime;
            if (_frame < 0)
            {
                _firstFrame = frame;
                _windowStart = now;
            }
            else
            {
                // This frame's delta is the last frame's length.
                float ms = Time.unscaledDeltaTime * 1000f;
                if (_scanFrame == _frame)
                {
                    _scanFrames++;
                    _scanMs += ms;
                    if (ms > _scanLongest)
                        _scanLongest = ms;
                }
                else
                {
                    _otherFrames++;
                    _otherMs += ms;
                    if (ms > _otherLongest)
                        _otherLongest = ms;
                }

                if (now - _windowStart >= WindowSeconds)
                {
                    Report(_frame - _firstFrame + 1);
                    for (int i = 0; i < Parts; i++)
                    {
                        Total[i] = 0L;
                        Worst[i] = 0L;
                    }

                    _bytesTotal = 0L;
                    _bytesWorst = 0L;

                    _rebuiltFrames = 0;
                    _scanMarkers = _scanFrames = _otherFrames = 0;
                    _scanMs = _otherMs = 0.0;
                    _scanLongest = _otherLongest = 0f;
                    _firstFrame = frame;
                    _windowStart = now;
                }
            }

            _frame = frame;
        }

        private static void Report(int frames)
        {
            VisorPostFxHost.Info(string.Format(CultureInfo.InvariantCulture,
                "frame cost us/frame (5 s, {0} frames): rig mean={1:F1} max={2:F1} | place mean={3:F1} max={4:F1} | "
                + "strip mean={5:F1} max={6:F1} (rebuilt {7} frames) | strip mesh mean={8:F1} max={9:F1} | "
                + "mesh mean={10:F1} max={11:F1} | hotbar mesh mean={12:F1} max={13:F1} | scan mean={14:F1} max={15:F1} | "
                + "light mean={16:F1} max={17:F1} | flicker mean={18:F1} max={19:F1} | glow mean={20:F1} max={21:F1} | "
                + "hairline scan mean={22:F1} max={23:F1} alloc mean={24:F0} max={25} B | "
                + "scan shown {26} frames, markers max {27} | frame ms scan mean={28:F2} max={29:F2} other mean={30:F2} max={31:F2}",
                frames,
                Mean(Rig, frames), Peak(Rig), Mean(Place, frames), Peak(Place),
                Mean(Strip, frames), Peak(Strip), _rebuiltFrames, Mean(StripMesh, frames), Peak(StripMesh),
                Mean(Mesh, frames), Peak(Mesh), Mean(HotbarMesh, frames), Peak(HotbarMesh), Mean(Scan, frames), Peak(Scan),
                Mean(Light, frames), Peak(Light), Mean(Flicker, frames), Peak(Flicker), Mean(Glow, frames), Peak(Glow),
                Mean(HairlineScan, frames), Peak(HairlineScan), (double)_bytesTotal / frames, _bytesWorst,
                _scanFrames, _scanMarkers, _scanFrames > 0 ? _scanMs / _scanFrames : 0.0, _scanLongest,
                _otherFrames > 0 ? _otherMs / _otherFrames : 0.0, _otherLongest));
        }

        private static double Mean(int part, int frames) => Total[part] * MicrosPerTick / frames;

        private static double Peak(int part) => Worst[part] * MicrosPerTick;
    }
}
