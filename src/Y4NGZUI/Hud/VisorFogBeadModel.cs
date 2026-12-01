using System;

namespace Y4NGZUI
{
    /// <summary>
    /// #1882 (R6-F): how many condensation beads the visor fog asks the rain simulation for and where they may form, as
    /// plain float math, engine-free so the regression rows run it. Beads form in dense fog, only where the fog has
    /// arrived and not yet cleared, and they and their trails wipe the fog. The order maps and the live soft rim are
    /// textures the CPU cannot read, so stand-ins place the beads: a soft rim guessed from the vanilla helmet's silhouette
    /// at rest, joined with the glass edge and mixed with a mid-grey map as the shader mixes the live rim, and the side
    /// map's u for steam. (u, v) are stage UV: u right, v up, both 0..1. Inputs are sanitised: NaN reads as 0 and inputs
    /// clamp.
    /// </summary>
    internal static class VisorFogBeadModel
    {
        internal const float BeadStartHaze = 0.35f; // haze where beads start to form
        internal const float BeadFullHaze = 0.75f; // haze where beads form at the full rate
        internal const float BeadsPerSecond = 5f; // beads per second at the full rate
        internal const float BeadClear = 0.75f; // share of the fog a bead or its trail wipes away
        internal const float BeadClearGain = 4f; // RainHeight level to wipe: a quarter of full height wipes fully

        // The vanilla helmet's silhouette at rest, for the soft rim guess (the live soft rim is a texture the CPU cannot read)
        internal const float RestAspect = 860f / 520f; // frame width over height the silhouette is measured at (Pilot's 860 x 520 camera)
        internal const float TopBandCentreHeight = 0.08f; // frame heights the helmet's top band hangs down at the frame centre, at rest
        internal const float TopBandSideHeight = 0.005f; // frame heights the top band hangs down at the left and right edges, at rest
        internal const float ChinWidth = 1f / 3f; // share of the frame width the chin piece spans, centred, at rest
        internal const float ChinHeight = 0.09f; // frame heights the chin piece rises from the bottom edge, at rest
        internal const float SoftRimInside = 0.24f; // frame heights onto the helmet at which the guessed soft rim is full; with SoftRimReach it fits the stage's soft rim (after the gain about 0.89 touching, 0.55 at 0.1, 0.26 at 0.2 frame heights, under 0.05 at 0.35)
        internal const float SoftRimReach = 0.36f; // frame heights from the silhouette at which the guessed soft rim has faded to 0

        /// <summary>Beads per second the fog asks for: 0 up to <see cref="BeadStartHaze"/>, full from <see cref="BeadFullHaze"/>, faded out below strength 1.</summary>
        internal static float Rate(float haze, float strength) =>
            BeadsPerSecond * VisorFogModel.SmoothStep(BeadStartHaze, BeadFullHaze, haze)
            * Math.Min(1f, VisorFogModel.Strength(strength));

        /// <summary>The share of the fog wiped under a rain height: 0 dry, <see cref="BeadClear"/> from a quarter of full height.</summary>
        internal static float Wipe(float rainHeight) =>
            BeadClear * VisorFogModel.Clamp01(rainHeight * BeadClearGain);

        /// <summary>
        /// The guessed soft rim at (u, v), before the gain: one profile along every part of the helmet edge, by the signed
        /// distance in frame heights to the nearer of the top band and the chin piece at rest (negative on the helmet),
        /// full <see cref="SoftRimInside"/> onto the helmet and gone <see cref="SoftRimReach"/> into the glass.
        /// </summary>
        internal static float ApproxSoftRim(float u, float v)
        {
            u = VisorFogModel.Clamp01(u);
            v = VisorFogModel.Clamp01(v);
            float x = 2f * u - 1f;
            float toTop = 1f - (TopBandSideHeight + (TopBandCentreHeight - TopBandSideHeight) * (1f - x * x)) - v;
            float across = (Math.Abs(u - 0.5f) - ChinWidth / 2f) * RestAspect;
            float up = v - ChinHeight;
            float toChin = across > 0f || up > 0f
                ? (float)Math.Sqrt(Math.Max(0f, across) * Math.Max(0f, across) + Math.Max(0f, up) * Math.Max(0f, up))
                : Math.Max(across, up);
            return 1f - VisorFogModel.SmoothStep(-SoftRimInside, SoftRimReach, Math.Min(toTop, toChin));
        }

        /// <summary>
        /// The guessed rimNear at (u, v): <see cref="VisorFogFrontModel.RimNear(float, float, float, float)"/> of the
        /// guessed soft rim at rest (screen UV is helmet UV), so the gain and the glass edge are the shader's own.
        /// </summary>
        internal static float ApproxRimNear(float u, float v)
        {
            u = VisorFogModel.Clamp01(u);
            v = VisorFogModel.Clamp01(v);
            return VisorFogFrontModel.RimNear(ApproxSoftRim(u, v), u, v, RestAspect);
        }

        /// <summary>The weather arrive order stand-in: <see cref="VisorFogFrontModel.ArriveOrder"/> of the guessed rimNear and a mid-grey map.</summary>
        internal static float ApproxRimOrder(float u, float v) =>
            VisorFogFrontModel.ArriveOrder(ApproxRimNear(u, v), 0.5f, VisorFogFrontModel.RimOrderShare);

        /// <summary>The side order stand-in: the side map's u (0 at the valve's edge).</summary>
        internal static float ApproxSideOrder(float u, bool mirrored) =>
            VisorFogModel.Clamp01(VisorFogFrontModel.SideU(u, mirrored));

        /// <summary>The clear order stand-in: <see cref="VisorFogFrontModel.ClearOrder"/> of the guessed rimNear and a mid-grey map.</summary>
        internal static float ApproxClearOrder(float u, float v) =>
            VisorFogFrontModel.ClearOrder(ApproxRimNear(u, v), 0.5f, VisorFogFrontModel.RimOrderShare);

        /// <summary>The chance in [0, 1] a bead may form at (u, v): the fog amount there at mid noise, by the stand-in orders.</summary>
        internal static float SpawnWeight(float u, float v, float arriveFront, float clearFront, bool steamSource, bool mirrored) =>
            VisorFogFrontModel.Amount(arriveFront, clearFront,
                steamSource ? ApproxSideOrder(u, mirrored) : ApproxRimOrder(u, v),
                ApproxClearOrder(u, v), 0.5f);
    }

    /// <summary>
    /// #1882 (R6-F): the fog stage publishes its bead request each tick; the rain stage and its simulation read it. Live
    /// while the fog stage runs and could draw, with or without fog, so beads left when the fog ends dry normally; the
    /// row off, Show Visor off, stages not allowed, or a missing, dead or uncontrolled local player clear it at once.
    /// Client-local static state, cleared on teardown.
    /// </summary>
    internal static class VisorFogBeadLink
    {
        private static float _rate;
        private static float _arriveFront;
        private static float _clearFront;
        private static bool _steamSource;
        private static bool _mirrored;

        /// <summary>The fog stage runs (its row on, the visor shown, the local player alive and controlled) and its assets loaded, with or without fog.</summary>
        internal static bool Live { get; private set; }

        /// <summary>Beads per second the fog asks for; 0 when not <see cref="Live"/>.</summary>
        internal static float Rate => Live ? _rate : 0f;

        /// <summary>
        /// Publishes this tick's request. The rate clamps to [0, <see cref="VisorFogBeadModel.BeadsPerSecond"/>] and the
        /// fronts to their ranges, NaN as 0.
        /// </summary>
        internal static void Publish(bool live, float rate, float arriveFront, float clearFront, bool steamSource, bool mirrored)
        {
            Live = live;
            _rate = ClampTo(rate, VisorFogBeadModel.BeadsPerSecond);
            _arriveFront = ClampTo(arriveFront, 1f + VisorFogFrontModel.FrontDepth);
            _clearFront = ClampTo(clearFront, 1f + VisorFogFrontModel.ClearDepth);
            _steamSource = steamSource;
            _mirrored = mirrored;
        }

        /// <summary>Not live, rate 0, fronts 0.</summary>
        internal static void Clear()
        {
            Live = false;
            _rate = 0f;
            _arriveFront = 0f;
            _clearFront = 0f;
            _steamSource = false;
            _mirrored = false;
        }

        /// <summary><see cref="VisorFogBeadModel.SpawnWeight"/> with the published fronts; 0 when not <see cref="Live"/>.</summary>
        internal static float SpawnWeight(float u, float v) =>
            Live ? VisorFogBeadModel.SpawnWeight(u, v, _arriveFront, _clearFront, _steamSource, _mirrored) : 0f;

        private static float ClampTo(float value, float max) => value > 0f ? Math.Min(value, max) : 0f;
    }
}
