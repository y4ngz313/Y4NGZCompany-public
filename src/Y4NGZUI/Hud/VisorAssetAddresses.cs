namespace Y4NGZUI
{
    /// <summary>
    /// #1789 (W4-D): the asset paths inside <c>y4ngz-ui-visor.bundle</c>, one per row of the W4 visor bundle
    /// contract table, lowercase because bundles index by lowercased path. Engine-free so the regression rows can
    /// hold the same list without Unity.
    /// </summary>
    internal static class VisorAssetAddresses
    {
        /// <summary>Fog noise, fine layer: blurred white noise in R, 0..1, single channel, linear (256, repeat).</summary>
        internal const string FogNoiseHi = "assets/visor/fog/noise-hi.png";

        /// <summary>Fog noise, middle layer: the same, blurred more (128, repeat).</summary>
        internal const string FogNoiseMid = "assets/visor/fog/noise-mid.png";

        /// <summary>Fog noise, coarse layer: the same, blurred most (128, repeat).</summary>
        internal const string FogNoiseLo = "assets/visor/fog/noise-lo.png";

        /// <summary>#1882 (R6-C): frost crystals in helmet space: R = ice thickness, G = growth order (0 first, 1 last or no ice); two channels, linear (1024 x 512, mirror).</summary>
        internal const string FogFrostCrystals = "assets/visor/fog/frost-crystals.png";

        /// <summary>Weather fog arrive character: a lower R fogs a little sooner; the stage mixes it with its live soft rim; single channel, linear (512, clamp).</summary>
        internal const string FogOrderRim = "assets/visor/fog/order-rim.png";

        /// <summary>Fog arrive order, side first (valve on the left): R = 0 where the steam arrives first, 1 last (512, clamp).</summary>
        internal const string FogOrderSide = "assets/visor/fog/order-side.png";

        /// <summary>Fog clear character: a lower R dries a little sooner; the stage mixes it with its live soft rim (512, clamp).</summary>
        internal const string FogOrderClear = "assets/visor/fog/order-clear.png";

        /// <summary>Fog breath order: R = 0 where the breath fog arrives first, 1 last; single channel, linear (256, clamp).</summary>
        internal const string FogOrderBreath = "assets/visor/fog/order-breath.png";

        /// <summary>Condensation droplet relief: tangent-space normal map, BC5, linear (512, repeat).</summary>
        internal const string FogCondensationNormal = "assets/visor/fog/condensation-normal.png";

        /// <summary>Blood impact 1, a light impact. R = thickness, G = arrival order: 0 arrives first, 1 never; BC5, linear (512, clamp).</summary>
        internal const string BloodImpact1 = "assets/visor/blood/impact-1.png";

        /// <summary>Blood impact 2, a second light impact. R = thickness, G = arrival order: 0 arrives first, 1 never; BC5, linear (512, clamp).</summary>
        internal const string BloodImpact2 = "assets/visor/blood/impact-2.png";

        /// <summary>Blood impact heavy, a heavy impact. R = thickness, G = arrival order: 0 arrives first, 1 never; BC5, linear (512, clamp).</summary>
        internal const string BloodImpactHeavy = "assets/visor/blood/impact-heavy.png";

        /// <summary>Blood spray fine, a fine spray. R = thickness, G = arrival order: 0 arrives first, 1 never; BC5, linear (512, clamp).</summary>
        internal const string BloodSprayFine = "assets/visor/blood/spray-fine.png";

        /// <summary>Blood spray mixed, a mixed spray. R = thickness, G = arrival order: 0 arrives first, 1 never; BC5, linear (512, clamp).</summary>
        internal const string BloodSprayMixed = "assets/visor/blood/spray-mixed.png";

        /// <summary>Blood spray heavy, a heavy spray. R = thickness, G = arrival order: 0 arrives first, 1 never; BC5, linear (512, clamp).</summary>
        internal const string BloodSprayHeavy = "assets/visor/blood/spray-heavy.png";

        /// <summary>
        /// The six blood maps in the order the blood paint shader indexes them by (index 0..5): impact 1, impact 2, impact
        /// heavy, spray fine, spray mixed, spray heavy.
        /// </summary>
        internal static readonly string[] BloodMaps =
        {
            BloodImpact1,
            BloodImpact2,
            BloodImpactHeavy,
            BloodSprayFine,
            BloodSprayMixed,
            BloodSprayHeavy,
        };

        /// <summary>Fallback helmet rim in visor UV space: A = the helmet silhouette at rest, a top band and a chin piece (1024, clamp).</summary>
        internal const string HelmetRimMask = "assets/visor/helmet/rim-mask.png";

        /// <summary>
        /// #1882 (R6-C): the crack web, in helmet space with a 1.2 margin: R = distance to the nearest crack over DMAX (0 on a
        /// crack, 1 at 0.020 frame heights), G = the front at which that crack point arrives over 3 (1 = never). Linear,
        /// Clamp (1024 x 512).
        /// </summary>
        internal const string CrackWeb = "assets/visor/crack/web.png";

        /// <summary>
        /// #1882 (R6-C): the crack plates, in helmet space with a 1.2 margin: RG = the tilt of the glass plate (0.5 = flat),
        /// B = the front at which the plate comes free over 3 (release; 1 = never). Linear, Clamp (1024 x 512).
        /// </summary>
        internal const string CrackPlates = "assets/visor/crack/plates.png";

        /// <summary>
        /// The post-process blit shader <c>Hidden/Y4NGZ/Visor/Blit</c>: fullscreen-triangle copy, tinted copy or red-channel
        /// view of a source texture (one pass, no keywords). Its stage stays off when it is missing or unsupported.
        /// </summary>
        internal const string BlitShader = "assets/visor/shaders/visor-blit.shader";

        /// <summary>
        /// The fog stage's blur-pyramid level <c>Hidden/Y4NGZ/Visor/Downsample</c>: a 9-tap tent with an optional soft
        /// bright-pass (one pass, no keywords). The fog stage stays off when it is missing or unsupported.
        /// </summary>
        internal const string DownsampleShader = "assets/visor/shaders/visor-downsample.shader";

        /// <summary>
        /// The fog stage's shader <c>Hidden/Y4NGZ/Visor/FogComposite</c>: fog, glow, frost, breath, the wet edge and the rim
        /// shade over the sharp frame (pass 0 <c>VisorFogComposite</c>) and the rim spread for the soft rim (pass 1
        /// <c>VisorFogRimSpread</c>), no keywords. The fog stage stays off when it is missing or unsupported.
        /// </summary>
        internal const string FogCompositeShader = "assets/visor/shaders/visor-fog-composite.shader";

        /// <summary>
        /// #1882 (R6-R): the rain bead tile: many small fixed beads, RG = slope (128/255 flat), B = the wetness threshold a
        /// bead shows from (0.985 and up: no bead); linear RGB24 (uncompressed: BC7 moved dry texels under the cut),
        /// mipmapped, trilinear (512, repeat). The rain stage stays off without it.
        /// </summary>
        internal const string RainBeads = "assets/visor/rain/beads.png";

        /// <summary>
        /// The glass wear map, in helmet space: R smudges and wipe arcs, G scratches, B dust, A grime (gathered by the glass
        /// composite where the glass meets the frame); linear BC7 with alpha, mipmapped, trilinear (2048 x 1024, clamp).
        /// The glass stage draws no wear without it.
        /// </summary>
        internal const string HelmetWear = "assets/visor/helmet/wear.png";

        /// <summary>
        /// The rain height-field shader <c>Hidden/Y4NGZ/Visor/RainHeight</c>: instanced drop domes (pass 0 <c>VisorRainDrops</c>,
        /// max-blended into the height RT), instanced runner trail capsules (pass 1 <c>VisorRainTrail</c>, max-blended into
        /// the separate, persistent trail RT) and the fullscreen trail decay (pass 2 <c>VisorRainDecay</c>, which multiplies
        /// the trail RT by the keep factor). Its stage stays off when it is missing or unsupported.
        /// </summary>
        internal const string RainHeightShader = "assets/visor/shaders/visor-rain-height.shader";

        /// <summary>
        /// The separable Gaussian blur shader <c>Hidden/Y4NGZ/Visor/Blur</c>: one pass (<c>VisorBlur</c>), direction from a
        /// property, optional second texture combined with max. Its stage stays off when it is missing or unsupported.
        /// </summary>
        internal const string BlurShader = "assets/visor/shaders/visor-blur.shader";

        /// <summary>
        /// The levels shader <c>Hidden/Y4NGZ/Visor/Levels</c>: one pass (<c>VisorLevels</c>) remapping in-black, in-white,
        /// out-black and out-white. Its stage stays off when it is missing or unsupported.
        /// </summary>
        internal const string LevelsShader = "assets/visor/shaders/visor-levels.shader";

        /// <summary>
        /// The rain composite shader <c>Hidden/Y4NGZ/Visor/RainComposite</c>: one pass (<c>VisorRainComposite</c>) that
        /// refracts the live frame through the blurred height field. Its stage stays off when it is missing or unsupported.
        /// </summary>
        internal const string RainCompositeShader = "assets/visor/shaders/visor-rain-composite.shader";

        /// <summary>
        /// #1789 (W5-B): the blood canvas paint shader <c>Hidden/Y4NGZ/Visor/BloodPaint</c>: ages the canvas, lets rain
        /// level it and paints the arriving blood maps and the runs onto it (one pass, no keywords). The Blood stage stays off when it is
        /// missing or unsupported.
        /// </summary>
        internal const string BloodPaintShader = "assets/visor/shaders/visor-blood-paint.shader";

        /// <summary>
        /// #1789 (W5-B): the blood composite shader <c>Hidden/Y4NGZ/Visor/BloodComposite</c>: tints, refracts and glosses
        /// the frame under the canvas (one pass, no keywords). The Blood stage stays off when it is missing or unsupported.
        /// </summary>
        internal const string BloodCompositeShader = "assets/visor/shaders/visor-blood-composite.shader";

        /// <summary>
        /// The crack composite shader <c>Hidden/Y4NGZ/Visor/CrackComposite</c> (W5-C, #1882 R6-C): one pass, no keywords.
        /// It reads the crack web and plates in helmet space and draws how far the cracks have run from the front, flash,
        /// shard and tip, the helmet offset, scale and aspect and the screen-space key light. The crack lines darken the
        /// view and catch the key light, the view bends beside them and behind freed plates, and it never draws on the
        /// helmet rim. Crack light comes from the scene around each crack, so a black room gives black cracks. At front 0
        /// and flash 0 the source passes through unchanged. The crack stage stays off when the shader is missing or unsupported.
        /// </summary>
        internal const string CrackCompositeShader = "assets/visor/shaders/visor-crack-composite.shader";

        /// <summary>
        /// The glass shader <c>Hidden/Y4NGZ/Visor/Glass</c>: one pass (<c>VisorGlass</c>), no keywords. The visor glass
        /// on a clean visor too, over the glass field: a magnifying, darkening lip with a lit bevel line along the helmet's
        /// brow and chin, a cool tint toward them, a sliding sheen, a very bright light
        /// scattered on the glass as a veil and a streak, and the wear map where the light catches it. Away from the frame,
        /// off the sheen and outside a glare the source passes through unchanged. The glass stage stays
        /// off when it is missing or unsupported.
        /// </summary>
        internal const string GlassShader = "assets/visor/shaders/visor-glass.shader";

        /// <summary>
        /// The glass field shader <c>Hidden/Y4NGZ/Visor/GlassField</c>: one pass (<c>VisorGlassField</c>), no keywords. It
        /// gathers two blurred levels of the helmet rim mask into the glass field every visor composite reads (lip, reach
        /// and the direction toward the frame). Without it the glass is flat.
        /// </summary>
        internal const string GlassFieldShader = "assets/visor/shaders/visor-glass-field.shader";

        /// <summary>Soft glass crack, played when the crack level rises by one (mono, 44.1 kHz, about 0.35 s).</summary>
        internal const string CrackLightAudio = "assets/visor/audio/crack-light.wav";

        /// <summary>Hard glass crack, played when the crack level reaches 3 or jumps by two (mono, 44.1 kHz, about 0.6 s).</summary>
        internal const string CrackHardAudio = "assets/visor/audio/crack-hard.wav";

        /// <summary>
        /// Every address in the contract table's order: the 20 textures (fog 9, blood maps 6, helmet rim, crack 2, the
        /// rain bead tile, the glass wear), the 12 shaders (blit, downsample, fog composite, the four rain shaders, blood
        /// paint, blood composite, crack composite, glass, glass field), then the two audio clips: 34 rows.
        /// </summary>
        internal static readonly string[] All =
        {
            FogNoiseHi,
            FogNoiseMid,
            FogNoiseLo,
            FogFrostCrystals,
            FogOrderRim,
            FogOrderSide,
            FogOrderClear,
            FogOrderBreath,
            FogCondensationNormal,
            BloodImpact1,
            BloodImpact2,
            BloodImpactHeavy,
            BloodSprayFine,
            BloodSprayMixed,
            BloodSprayHeavy,
            HelmetRimMask,
            CrackWeb,
            CrackPlates,
            RainBeads,
            HelmetWear,
            BlitShader,
            DownsampleShader,
            FogCompositeShader,
            RainHeightShader,
            BlurShader,
            LevelsShader,
            RainCompositeShader,
            BloodPaintShader,
            BloodCompositeShader,
            CrackCompositeShader,
            GlassShader,
            GlassFieldShader,
            CrackLightAudio,
            CrackHardAudio,
        };

        /// <summary>True for a shader address (loaded as a <c>Shader</c>, not a <c>Texture2D</c>).</summary>
        internal static bool IsShader(string address) =>
            address != null && address.EndsWith(".shader", System.StringComparison.Ordinal);

        /// <summary>True for an audio address (loaded as an <c>AudioClip</c>).</summary>
        internal static bool IsAudio(string address) =>
            address != null && address.EndsWith(".wav", System.StringComparison.Ordinal);
    }
}
