using System;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// The visor glass at the ship terminal (<see cref="VisorTerminalGlass"/>): the rim bend eases to 0 and the glare to
    /// half over a quarter second of real time, both return on leaving, the ease clears whenever the stage is off, and a
    /// paused frame moves nothing.
    /// </summary>
    internal static class VisorTerminalGlassRows
    {
        private const float Frame = 1f / 60f;
        private const float Bend = 1f;
        private const float Glare = 1.6f;

        internal static void Run(Action<bool, string> assert)
        {
            TheBendEasesOutAndBack(assert);
            TheGlareHalves(assert);
            AnInactiveStageClearsTheEase(assert);
            APausedFrameHoldsTheEase(assert);
        }

        // ---------------------------------------------------------------- VTG-EASE

        private static void TheBendEasesOutAndBack(Action<bool, string> assert)
        {
            float ease = 0f;
            int frames = 0;
            while (frames * Frame < 0.2f)
            {
                ease = VisorTerminalGlass.Step(ease, true, true, Frame);
                frames++;
            }

            assert(VisorTerminalGlass.RimBend(Bend, ease) > 0f,
                $"VTG-EASE: after 0.2 s at the terminal the bend must not be gone yet (bend {VisorTerminalGlass.RimBend(Bend, ease)}).");

            while (frames * Frame < VisorTerminalGlass.EaseSeconds + Frame)
            {
                ease = VisorTerminalGlass.Step(ease, true, true, Frame);
                frames++;
            }

            assert(VisorTerminalGlass.RimBend(Bend, ease) == 0f,
                $"VTG-EASE: by 0.25 s (one frame's tolerance) at the terminal the bend must be 0 (bend {VisorTerminalGlass.RimBend(Bend, ease)}).");

            int back = 0;
            while (back * Frame < VisorTerminalGlass.EaseSeconds + Frame)
            {
                ease = VisorTerminalGlass.Step(ease, true, false, Frame);
                back++;
            }

            assert(VisorTerminalGlass.RimBend(Bend, ease) == Bend,
                $"VTG-EASE: after leaving the terminal the bend must be back to its setting within the same window (bend {VisorTerminalGlass.RimBend(Bend, ease)}).");
        }

        // ---------------------------------------------------------------- VTG-GLARE

        private static void TheGlareHalves(Action<bool, string> assert)
        {
            assert(VisorTerminalGlass.Glare(Glare, 1f) == 0.5f * Glare && VisorTerminalGlass.RimBend(Bend, 1f) == 0f,
                $"VTG-GLARE: at full ease the glare must be half its setting and the bend 0 (glare {VisorTerminalGlass.Glare(Glare, 1f)}, bend {VisorTerminalGlass.RimBend(Bend, 1f)}).");
            assert(VisorTerminalGlass.Glare(Glare, 0f) == Glare && VisorTerminalGlass.RimBend(Bend, 0f) == Bend,
                $"VTG-GLARE: away from the terminal the glare and the bend must equal their settings (glare {VisorTerminalGlass.Glare(Glare, 0f)}, bend {VisorTerminalGlass.RimBend(Bend, 0f)}).");
            float mid = VisorTerminalGlass.Glare(Glare, 0.5f);
            assert(mid < Glare && mid > 0.5f * Glare,
                $"VTG-GLARE: half way the glare must lie between its setting and half of it (glare {mid}).");
        }

        // ---------------------------------------------------------------- VTG-STOP

        private static void AnInactiveStageClearsTheEase(Action<bool, string> assert)
        {
            assert(VisorTerminalGlass.Step(1f, false, true, Frame) == 0f && VisorTerminalGlass.Step(0.4f, false, false, Frame) == 0f
                    && VisorTerminalGlass.Step(1f, false, true, 0f) == 0f,
                "VTG-STOP: a stage that is off (death, immersion off, round reset) must return 0 whatever the ease was.");
        }

        // ---------------------------------------------------------------- VTG-PAUSE

        private static void APausedFrameHoldsTheEase(Action<bool, string> assert)
        {
            assert(VisorTerminalGlass.Step(0.4f, true, true, 0f) == 0.4f && VisorTerminalGlass.Step(0.4f, true, false, 0f) == 0.4f
                    && VisorTerminalGlass.Step(0.4f, true, true, float.NaN) == 0.4f && VisorTerminalGlass.Step(0.4f, true, false, -1f) == 0.4f,
                "VTG-PAUSE: a frame with no time (0, NaN or negative) must leave the ease where it was.");
            assert(VisorTerminalGlass.Step(0.4f, true, true, 100f) == 1f && VisorTerminalGlass.Step(0.4f, true, false, 100f) == 0f,
                "VTG-PAUSE: a huge time step must clamp the ease to 1 at the terminal and 0 away from it.");
        }
    }
}
