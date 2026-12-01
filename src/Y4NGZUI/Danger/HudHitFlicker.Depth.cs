namespace Y4NGZUI
{
    /// <summary>
    /// The hit flicker's numbers and per-frame route, engine-free so the test projects link them. The dip is one flat step,
    /// as long as the hit sound is heard (<see cref="HudHitDip"/>) and as deep as the hit is heavy, strength01 being
    /// clamp01(damage / 50). On the stock HUD it is HUD opacity's dip factor 1 - <see cref="Depth"/>, from
    /// <see cref="LightDepth"/> for the lightest hit to <see cref="HeavyDepth"/> for the heaviest. On the Immersive frame it is
    /// the display brightness <see cref="LowestFor"/>: piecewise linear between the knots <see cref="LightStrength"/>
    /// (1 damage), <see cref="MidStrength"/> (20) and <see cref="HeavyStrength"/> (50 and more), 0.20 / 0.10 / 0.05, the
    /// first knot's below it.
    /// </summary>
    internal static partial class HudHitFlicker
    {
        internal const float WakeShare = 0.7f; // a hit on a resting HUD starts the sound and the dip once every element it woke shows this share
        internal const float MaxWakeSeconds = 0.6f; // or this long after the hit, whichever comes first

        internal const float LightDepth = 0.4f; // the lightest hit takes the stock HUD to 60 % of its alpha
        internal const float HeavyDepth = 1f - HudOpacity.DipMin; // the heaviest hit takes it to HUD opacity's floor

        internal const float LightStrength = 0.02f; // the first knot, 1 damage
        internal const float MidStrength = 0.4f; // 20 damage
        internal const float HeavyStrength = 1f; // 50 damage and more
        internal const float LightLowest = 0.2f; // the frame's display brightness at each knot
        internal const float MidLowest = 0.1f;
        internal const float HeavyLowest = 0.05f;

        /// <summary>The stock dip's depth for a hit of <paramref name="strength01"/>, clamped to 0..1 (not a number is 0).</summary>
        internal static float Depth(float strength01) => LightDepth + (HeavyDepth - LightDepth) * Clamp01(strength01);

        /// <summary>The Immersive frame's display brightness during the dip of a hit of <paramref name="strength01"/> (not a number is 0).</summary>
        internal static float LowestFor(float strength01)
        {
            if (!(strength01 > LightStrength))
                return LightLowest;
            if (strength01 < MidStrength)
                return LightLowest + (MidLowest - LightLowest) * (strength01 - LightStrength) / (MidStrength - LightStrength);
            if (strength01 < HeavyStrength)
                return MidLowest + (HeavyLowest - MidLowest) * (strength01 - MidStrength) / (HeavyStrength - MidStrength);
            return HeavyLowest;
        }

        /// <summary>The value clamped to 0..1; not a number is 0.</summary>
        internal static float Clamp01(float value) => value > 0f ? (value < 1f ? value : 1f) : 0f;

        /// <summary>
        /// Where one frame's hit goes, so every surface takes it exactly once. While the Immersive frame draws
        /// (<paramref name="frameDrives"/>) its surfaces take the dip's <paramref name="brightness"/> through the flicker model
        /// (<paramref name="modelBrightness"/>) and HUD opacity's dip stays at its maximum, the stock HUD under it being
        /// hidden. Else HUD opacity's dip is the stock <paramref name="factor"/>, which every always-on layer takes through m,
        /// and the model's brightness is 1. Read every frame, so a hand-over in the middle of a dip moves the whole of it
        /// at once.
        /// </summary>
        internal static void Route(bool frameDrives, float factor, float brightness, out float opacityDip, out float modelBrightness)
        {
            opacityDip = frameDrives ? HudOpacity.Max : factor;
            modelBrightness = frameDrives ? brightness : 1f;
        }

        /// <summary>
        /// Whether the tick has nothing to do: no dip <paramref name="running"/>, and HUD opacity's dip and the model's
        /// brightness it last handed out both back at rest. A dip that ended outside the tick (a restart onto a clip that
        /// has not loaded) leaves them dimmed, so the next tick routes once more and puts them back.
        /// </summary>
        internal static bool Settled(bool running, float appliedDip, float modelBrightness) =>
            !running && appliedDip == HudOpacity.Max && modelBrightness == 1f;
    }
}
