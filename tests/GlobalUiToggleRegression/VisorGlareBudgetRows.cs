using System;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// The glare's light budget (<see cref="VisorGlareBudget"/>): a small bright light keeps full glare, a frame full of
    /// bright surface is scaled down so its glare carries no more light than the budget, and the scale eases rather than
    /// jumps. The frame means are the modelled means of the smallest glare level at threshold 0.30 for the Pilot frames
    /// the budget was fitted on.
    /// </summary>
    internal static class VisorGlareBudgetRows
    {
        private const float ShipLamp = 0.00125f; // the ship's ceiling lamp in a dark ship
        private const float Overcast = 0.0015f; // outdoors under an overcast sky
        private const float LitRoom = 0.0266f; // the brightly lit facility entrance room with a blown-out door window
        private const float Snow = 0.1766f; // 60 % of the frame bright snow
        private const float Frame = 1f / 60f;

        internal static void Run(Action<bool, string> assert)
        {
            ASmallLightKeepsFullGlare(assert);
            ABrightFrameIsHeldToTheBudget(assert);
            TheScaleEases(assert);
            TheLogStepsByQuarters(assert);
            TheLogStaysQuiet(assert);
        }

        // ---------------------------------------------------------------- VGB-SMALL

        private static void ASmallLightKeepsFullGlare(Action<bool, string> assert)
        {
            assert(VisorGlareBudget.Scale(ShipLamp) == 1f && VisorGlareBudget.Scale(Overcast) == 1f
                    && VisorGlareBudget.Scale(VisorGlareBudget.Budget) == 1f,
                $"VGB-SMALL: the ship lamp, an overcast sky and a mean at the budget must keep full glare (got {VisorGlareBudget.Scale(ShipLamp)}, {VisorGlareBudget.Scale(Overcast)}).");
            assert(VisorGlareBudget.Scale(0f) == 1f && VisorGlareBudget.Scale(-1f) == 1f && VisorGlareBudget.Scale(float.NaN) == 1f,
                "VGB-SMALL: nothing measured (0, below 0 or NaN) must keep full glare.");
        }

        // ---------------------------------------------------------------- VGB-BUDGET

        private static void ABrightFrameIsHeldToTheBudget(Action<bool, string> assert)
        {
            float room = VisorGlareBudget.Scale(LitRoom);
            assert(Math.Abs(room - 0.45f) < 0.05f,
                $"VGB-BUDGET: the lit room must glare at about 0.45 of full strength, as threshold 0.48 would give it (got {room}).");
            float snow = VisorGlareBudget.Scale(Snow);
            assert(snow < 0.1f && Math.Abs(snow * Snow - VisorGlareBudget.Budget) < 1e-6f,
                $"VGB-BUDGET: a frame of bright snow must be scaled so its glare carries only the budget's light (got {snow}).");
            assert(VisorGlareBudget.Scale(2f * VisorGlareBudget.Budget) == 0.5f && VisorGlareBudget.Scale(float.PositiveInfinity) == 0f,
                "VGB-BUDGET: twice the budget must halve the glare, and an infinite mean must turn it off.");
        }

        // ---------------------------------------------------------------- VGB-EASE

        private static void TheScaleEases(Action<bool, string> assert)
        {
            float target = VisorGlareBudget.Scale(LitRoom);
            float scale = VisorGlareBudget.Ease(1f, target, Frame);
            assert(scale < 1f && 1f - scale < 0.05f,
                $"VGB-EASE: entering the lit room must not drop the glare at once (one frame: {scale}).");

            scale = 1f;
            int frames = 0;
            while (scale > 0f && frames < 1000)
            {
                scale = VisorGlareBudget.Ease(scale, 0f, Frame);
                frames++;
            }

            assert(scale == 0f && Math.Abs(frames * Frame - VisorGlareBudget.EaseSeconds) <= 2f * Frame,
                $"VGB-EASE: a full swing from 1 to 0 must take about {VisorGlareBudget.EaseSeconds} s (took {frames} frames).");
            assert(VisorGlareBudget.Ease(0.5f, 0.6f, 1f) == 0.6f && VisorGlareBudget.Ease(0.5f, 0.4f, 1f) == 0.4f
                    && VisorGlareBudget.Ease(0.5f, 1f, 0f) == 0.5f && VisorGlareBudget.Ease(0.5f, 1f, float.NaN) == 0.5f,
                "VGB-EASE: the scale must never pass its target, and must hold without time passing.");
        }

        // ---------------------------------------------------------------- VGB-BAND

        private static void TheLogStepsByQuarters(Action<bool, string> assert)
        {
            assert(VisorGlareBudget.Band(1f) == 4 && VisorGlareBudget.Band(0.8f) == 3 && VisorGlareBudget.Band(0.5f) == 2
                    && VisorGlareBudget.Band(0.3f) == 1 && VisorGlareBudget.Band(0.1f) == 0 && VisorGlareBudget.Band(float.NaN) == 0,
                "VGB-BAND: the scale's log line must step at 1, 0.75, 0.5 and 0.25.");
        }

        // ---------------------------------------------------------------- VGB-LOG

        private static void TheLogStaysQuiet(Action<bool, string> assert)
        {
            const float Settled = 10f;
            int half = VisorGlareBudget.Band(0.5f);
            assert(VisorGlareBudget.LogDue(1f, 1f, -1, 0f),
                "VGB-LOG: the first scale line after the glare starts must always log.");
            assert(!VisorGlareBudget.LogDue(0.49f, 0.49f, half, Settled) && !VisorGlareBudget.LogDue(0.52f, 0.52f, VisorGlareBudget.Band(0.3f), Settled),
                "VGB-LOG: a lit room resting on the 0.5 step must not log again for crossing it by less than the margin.");
            assert(VisorGlareBudget.LogDue(0.44f, 0.44f, half, Settled) && VisorGlareBudget.LogDue(0.6f, 0.6f, VisorGlareBudget.Band(0.3f), Settled)
                    && VisorGlareBudget.LogDue(0.9f, 0.9f, VisorGlareBudget.Band(1f), Settled),
                "VGB-LOG: a settled scale past the margin of the step last logged must log.");
            assert(!VisorGlareBudget.LogDue(0.7f, 0.45f, VisorGlareBudget.Band(1f), Settled),
                "VGB-LOG: a scale still easing toward its target must not log.");
            assert(!VisorGlareBudget.LogDue(0.3f, 0.3f, half, 1.9f) && VisorGlareBudget.LogDue(0.3f, 0.3f, half, 2f)
                    && !VisorGlareBudget.LogDue(0.3f, 0.3f, half, float.NaN),
                "VGB-LOG: a line must wait two seconds after the last one.");
        }
    }
}
