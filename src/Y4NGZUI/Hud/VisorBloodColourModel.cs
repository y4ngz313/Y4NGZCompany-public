using System;

namespace Y4NGZUI
{
    /// <summary>
    /// #1882 (R6-B): how one kind of blood colours the glass in the composite: its absorption per unit of optical depth
    /// (Beer-Lambert, linear RGB) and the colour it gives back under light.
    /// </summary>
    internal struct VisorBloodOptics
    {
        internal float SigmaR; // absorption, red
        internal float SigmaG; // absorption, green
        internal float SigmaB; // absorption, blue
        internal float BodyR; // own colour under light, red
        internal float BodyG; // own colour under light, green
        internal float BodyB; // own colour under light, blue

        internal VisorBloodOptics(float sigmaR, float sigmaG, float sigmaB, float bodyR, float bodyG, float bodyB)
        {
            SigmaR = sigmaR;
            SigmaG = sigmaG;
            SigmaB = sigmaB;
            BodyR = bodyR;
            BodyG = bodyG;
            BodyB = bodyB;
        }
    }

    /// <summary>
    /// #1882 (R6-B): a BloodVFX tint to the optics of the creature's blood on the glass. The tint is the caller's
    /// <c>BloodFXTintRule</c> tint (what pure red becomes), unchanged; alpha 0 or less means the authored red. The
    /// creature's optics share out human blood's total absorption by the hue of the colour BloodVFX draws
    /// (<c>preview-visor.py</c> <c>creature_optics</c>, :1185-1196). Engine-free and allocation-free so the regression
    /// rows and the bundle builder's GPU checks run it.
    /// </summary>
    internal static class VisorBloodColourModel
    {
        // 0.69: the saturation of BloodVFX's authored main colour (0.42, 0.13, 0.13), (0.42 - 0.13) / 0.42
        // (docs/BLOODFX_CREATURE_BLOOD.md:456-458). BloodVFX multiplies the tint's saturation by it and takes the hue from
        // the tint, so the drawn colour is the tint pulled this far toward its own brightest channel, up to a scale the
        // optics ignore. For the Bracken tint (0.32, 0.44, 0.06) it gives (0.357, 0.44, 0.178): as shares of the brightest
        // channel, red is 0.7 % and blue 1.2 % below BloodVFX's drawn Bracken colour (0.152, 0.186, 0.076). The glass
        // colour against that drawn colour's optics: absorption (1.387, 0.582, 4.081) against (1.377, 0.589, 4.084),
        // +0.69 %, -1.20 % and -0.06 % per channel; body (0.1749, 0.240, 0.0339) against (0.1768, 0.240, 0.0354), -1.05 %,
        // 0 % and -4.4 % (blue). Only against each vector's largest channel is every difference under 1 % (0.23 %, 0.17 %,
        // 0.06 % and 0.78 %, 0 %, 0.65 %).
        internal const float DrawnSaturation = (0.42f - 0.13f) / 0.42f;
        internal const float NormalisedFloor = 0.02f; // pv:1189: a channel's share of the brightest never reads below this
        internal const float NormalisedCeiling = 0.86f; // pv:1189: the brightest channel still passes only this much per unit depth
        internal const float CreatureSaturation = 1.5f; // pv:1064: the body colour is pushed this far from grey so it reads on a dark scene
        internal const float BodyShareOfHuman = 0.8f; // pv:1195: the body's brightest channel is this share of human blood's brightest
        private const float Guard = 1e-6f; // pv:1189, :1195: the two divisions never divide by less than this

        /// <summary>Human blood: <see cref="VisorBloodModel"/>'s absorption and body colour. The optics of the authored red.</summary>
        internal static VisorBloodOptics Human => new VisorBloodOptics(
            VisorBloodModel.HumanSigmaR, VisorBloodModel.HumanSigmaG, VisorBloodModel.HumanSigmaB,
            VisorBloodModel.HumanBodyR, VisorBloodModel.HumanBodyG, VisorBloodModel.HumanBodyB);

        /// <summary>True for a tint that takes the creature path: alpha above 0. Alpha 0 or less, or NaN, is the authored red.</summary>
        internal static bool IsTinted(float alpha) => alpha > 0f;

        /// <summary>
        /// The optics of the blood a tint (r, g, b, <paramref name="a"/>) draws. A tint with alpha above 0 (a red one
        /// too) takes the creature path: true, and <see cref="Optics"/> of <see cref="Drawn"/>. Otherwise false and the
        /// <see cref="Human"/> optics.
        /// </summary>
        internal static bool TryCreature(float r, float g, float b, float a, out VisorBloodOptics optics)
        {
            if (!IsTinted(a))
            {
                optics = Human;
                return false;
            }

            Drawn(r, g, b, out float dr, out float dg, out float db);
            optics = Optics(dr, dg, db);
            return true;
        }

        /// <summary>
        /// The colour BloodVFX draws for a tint, up to its brightness: each channel sanitised as <c>BloodFXTintRule</c>
        /// does (NaN to 0, then clamped to 0..1), then pulled toward the brightest by <see cref="DrawnSaturation"/>:
        /// <c>c = max - (max - channel) x 0.69</c>.
        /// </summary>
        internal static void Drawn(float r, float g, float b, out float drawnR, out float drawnG, out float drawnB)
        {
            r = Sanitise(r);
            g = Sanitise(g);
            b = Sanitise(b);
            float max = Math.Max(r, Math.Max(g, b));
            drawnR = max - (max - r) * DrawnSaturation;
            drawnG = max - (max - g) * DrawnSaturation;
            drawnB = max - (max - b) * DrawnSaturation;
        }

        /// <summary>
        /// pv's <c>creature_optics</c> of a drawn colour (linear RGB, 0..1): absorption <c>-ln(n)</c> of the colour as a
        /// share of its brightest channel (clamped to <see cref="NormalisedFloor"/>..1, times
        /// <see cref="NormalisedCeiling"/>), scaled to human blood's total; body: the colour pushed
        /// <see cref="CreatureSaturation"/> from its grey, cut at 0, its brightest channel at
        /// <see cref="BodyShareOfHuman"/> of human blood's. Black gives equal absorption and no body: a dark, neutral liquid.
        /// </summary>
        internal static VisorBloodOptics Optics(float r, float g, float b)
        {
            float max = Math.Max(Math.Max(r, Math.Max(g, b)), Guard);
            float sr = -(float)Math.Log(Normalised(r / max));
            float sg = -(float)Math.Log(Normalised(g / max));
            float sb = -(float)Math.Log(Normalised(b / max));
            // Each term is at least -ln(0.86), so the sum is never 0.
            float total = (VisorBloodModel.HumanSigmaR + VisorBloodModel.HumanSigmaG + VisorBloodModel.HumanSigmaB) / (sr + sg + sb);

            float grey = r * VisorBloodModel.LumaR + g * VisorBloodModel.LumaG + b * VisorBloodModel.LumaB;
            float br = Math.Max(0f, grey + (r - grey) * CreatureSaturation);
            float bg = Math.Max(0f, grey + (g - grey) * CreatureSaturation);
            float bb = Math.Max(0f, grey + (b - grey) * CreatureSaturation);
            float bodyMax = Math.Max(VisorBloodModel.HumanBodyR, Math.Max(VisorBloodModel.HumanBodyG, VisorBloodModel.HumanBodyB));
            float body = bodyMax * BodyShareOfHuman / Math.Max(Math.Max(br, Math.Max(bg, bb)), Guard);

            return new VisorBloodOptics(sr * total, sg * total, sb * total, br * body, bg * body, bb * body);
        }

        private static float Normalised(float share)
        {
            float n = share < NormalisedFloor ? NormalisedFloor : share > 1f ? 1f : share;
            return n * NormalisedCeiling;
        }

        private static float Sanitise(float channel)
        {
            if (float.IsNaN(channel) || channel <= 0f)
                return 0f;
            return channel >= 1f ? 1f : channel;
        }
    }
}
