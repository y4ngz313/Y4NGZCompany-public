// #1789 W5-F, #1882 R6-F (design version 2.3, on-glass): the visor fog composite, the last draw of VisorFogStage, and the
// rim spread that builds its soft rim. Drawn with HDUtils.DrawFullScreen (DrawProcedural, 3 vertices, no mesh), so the
// vertex stage builds the triangle from SV_VertexID. Two passes, no keywords: VisorFogComposite (index 0) and
// VisorFogRimSpread (index 1); the variant set is exactly one program per pass per graphics API. Each writes every pixel
// of its destination.
// The fog is condensation on the helmet glass. Its shape comes from the live helmet rim (the soft rim says how near the
// helmet edge a pixel is) and from the edges of the view (the glass goes on past them), its character from the authored
// order maps read in helmet space (which follows the helmet's on-screen offset and scale), and it is made from the
// scene: the view blurs and washes out behind it, a thin wet band on every fog front bends the scene read and catches
// light, and fine droplet grain scatters the scene inside the fog. The front, the wet band and the blur follow the
// cover (the fog before the grain); the grain and the slow thickness change thin only the colour layer (the density).
// Nothing drifts on a clock: only the thickness changes slowly in place, and only the fronts move.
// Inputs per frame: the sharp frame, its half and quarter blur, the eighth-size ambient (blurred twice) and glow
// (bright-pass) levels, the helmet rim mask (R, 1 on the helmet), the soft rim (R, the rim mask spread and blurred by
// pass 1 and the stage; high on and next to the helmet) and the rain height (R, VisorFrameInfo.RainHeight). On the
// material: three tiling noise layers, the frost crystals map (R ice thickness, G growth order, 0 first; mirror, so the
// ice folds back past the map's edge), the order maps order-rim, order-side, order-clear and order-breath (R, 0 first;
// clamp) and the condensation normal (rg, repeat). Normal maps decode as rg * 2 - 1
// (+x right, +y up). Every RT is a fixed-size Texture2D (UV scale 1, 1). GetFullScreenTriangleTexCoord returns the
// sampling UV of the texel each pixel covers, and HDRP renders into its RTs with the projection flipped for textures
// (GL.GetGPUProjectionMatrix(proj, true), HDCamera.cs), so v = 0 is the bottom edge of the frame on every renderer
// here; the PNGs are upright.
// Every tuning value is a uniform VisorFogStage sets from the models (one source of truth; the rim spread's taps and
// falloff from the stage's soft rim constants): the model constants once on the material, the per-frame values through
// a MaterialPropertyBlock. The defaults below are placeholders, never tuning.
// Mirrored term for term: HelmetUv (VisorHelmetSpaceModel.HelmetCoordinate); RimNear, GlassEdgeNear, ArriveOrder,
// ClearOrder, SideU, RaggedOrder, Arrived, Cleared, Amount, WetEdge, EdgeBend, EdgeRimFade, EdgeLight
// (VisorFogFrontModel); Thickness, RimThickness, NoiseFactor, Opacity, Cover, Scatter, BlurCover, BlurWeight,
// WideBlurWeight, RimShadow (VisorFogModel); Wipe (VisorFogBeadModel).
// ArriveFront, ClearFront, BloomFront, BreathFront, BreathWeight, BreathRect, RimShare, ThicknessPhase,
// RimShadowDarkness, the glass edge switch, FrostFront and the frost melt (VisorFrostMelt) arrive as per-frame uniforms.
// Identity: with no fog (cover, density and the frost front 0) the wet band and the scatter are 0, so the offset is 0,
// the scene is read at uv and the output is the source; at frost front 0 the ice and every frost term are exactly 0
// whatever the frost map holds and whatever the melt; on the helmet (rim 1, soft rim 1) EdgeRimFade is 0, so the offset
// is 0 again and compositing the helmet over the fog (by 1 - rim) returns the source.
// Texture reads per pixel: 15 always (source, half, quarter, ambient, glow; three noise layers; condensation normal;
// one arrive order by a uniform branch; clear order; rain height; frost crystals; rim; soft rim), plus order-side in the
// bloom branch and order-breath in the breath branch: 17 at most, plus the glass field's (visor-glass-field.hlsl); inside
// the lip band the rim is VisorRimMaskAt's (2 reads, or 2 more than its edge reads at the edge itself, so the half-size
// mask's raster steps do not show where fog meets the helmet). Every
// helmet-space read (the orders, the grain, the condensation, the breath rect, the glass edge) is at the pixel's place on
// the helmet at rest (VisorRigHelmetUv, then HelmetUv), so the fog rides the helmet's sway; the source, the blurs, the
// ambient, the glow, the rim and the soft rim stay at screen UV. The frost crystals and the rain height are read at that
// helmet UV through the glass warp (VisorGlassWarp, the helmet UV itself on flat glass), the refraction offset is scaled
// by VisorGlassBend, and the ice glints take the key light (VisorKeyDirection, VisorKeyColour) on the glass normal
// leaning toward the frame (VisorGlassNormal's lean mirrored, as the rain's). The reads of pass 1 are its own (see
// there).
Shader "Hidden/Y4NGZ/Visor/FogComposite"
{
    Properties
    {
        [NoScaleOffset] _VisorSource ("Sharp frame", 2D) = "black" {}
        [NoScaleOffset] _VisorHalf ("Half-size blur", 2D) = "black" {}
        [NoScaleOffset] _VisorQuarter ("Quarter-size blur", 2D) = "black" {}
        [NoScaleOffset] _VisorAmbient ("Eighth-size ambient (blurred twice)", 2D) = "black" {}
        [NoScaleOffset] _VisorGlow ("Eighth-size glow (bright-pass)", 2D) = "black" {}
        [NoScaleOffset] _VisorRimMask ("Helmet rim (R)", 2D) = "black" {}
        [NoScaleOffset] _VisorSoftRim ("Soft rim (R, the rim mask blurred)", 2D) = "black" {}
        [NoScaleOffset] _VisorRainHeight ("Rain height (R)", 2D) = "black" {}
        [NoScaleOffset] _VisorNoiseHi ("Fine noise (R)", 2D) = "gray" {}
        [NoScaleOffset] _VisorNoiseMid ("Middle noise (R)", 2D) = "gray" {}
        [NoScaleOffset] _VisorNoiseLo ("Coarse noise (R)", 2D) = "gray" {}
        [NoScaleOffset] _VisorFrost ("Frost crystals (R thickness, G order)", 2D) = "black" {}
        [NoScaleOffset] _VisorFogOrderRim ("Weather arrive order (R, 0 fogs first)", 2D) = "white" {}
        [NoScaleOffset] _VisorFogOrderSide ("Steam arrive order from the left (R, 0 fogs first)", 2D) = "white" {}
        [NoScaleOffset] _VisorFogOrderClear ("Clear order (R, 0 clears first)", 2D) = "white" {}
        [NoScaleOffset] _VisorFogOrderBreath ("Breath patch order (R, 0 at the mouth)", 2D) = "white" {}
        [NoScaleOffset] _VisorFogCondensation ("Droplet grain (rg unit normal)", 2D) = "bump" {}
        _VisorFogFrame ("Frame (haze, frost front, strength, aspect)", Vector) = (0, 0, 0, 1)
        _VisorFogFront ("Fronts (arrive, clear, steam source, mirror)", Vector) = (0, 0, 0, 0)
        _VisorFogHelmet ("Helmet (offset u, offset v, scale, thickness phase)", Vector) = (0, 0, 1, 0)
        _VisorFogRim ("Rim (share, centre thickness, shadow darkness, glass edge on)", Vector) = (0, 1, 0, 0)
        _VisorFogBloom ("Steam bloom (front, mirror), frost melt", Vector) = (0, 0, 0, 0)
        _VisorFogBreath ("Breath (front, weight)", Vector) = (0, 0, 0, 0)
        _VisorFogBreathRect ("Breath rect in helmet UV (u0, v0, width, height)", Vector) = (0, 0, 1, 1)
        _VisorFogTiling ("Tiling (fine, middle, coarse, unused)", Vector) = (1, 1, 1, 0)
        _VisorFogWeights ("Noise weights (fine, middle, coarse), condensation tiling", Vector) = (0, 0, 0, 1)
        _VisorFogShape ("Shape (MaxOpacity, ClearDepth, BeadClear, BeadClearGain)", Vector) = (0, 1, 0, 0)
        _VisorFogFrontShape ("Front (FrontDepth, FrontEdge, FrontEdgeOpacity, FrontRagged)", Vector) = (1, 1, 0, 0)
        _VisorFogNoise ("Noise (depth, contrast, frosted density, frosted density full)", Vector) = (0, 0, 0, 1)
        _VisorFogFrostParams ("Frost (opacity)", Vector) = (0, 0, 0, 0)
        _VisorFogColour ("Colour (FogGrey, GreyMix, NightCap, GlowGain)", Vector) = (0, 0, 0, 0)
        _VisorFogLayer ("Layer (ThicknessDepth, BloomOpacity, ScatterStrength, WideBlurFull)", Vector) = (0, 0, 0, 1)
        _VisorFogRimShape ("Rim shape (SoftRimGain, RimShadowStart, RimShadowFull, RimBlur)", Vector) = (0, 0, 1, 0)
        _VisorFogGlassEdge ("Glass edge (reach, side gap, bottom gap, top gap; frame heights)", Vector) = (1, 0, 0, 0)
        _VisorFogEdge ("Wet edge (peak cover, end cover, bend per slope, highlight)", Vector) = (0, 1, 0, 0)
        _VisorFogEdgeFade ("Wet edge (highlight scene share, rim fade start, rim fade end, bend max)", Vector) = (0, 0, 1, 0)
        _VisorSpreadStep ("Rim spread tap step (u, v in UV; frame heights; taps per side)", Vector) = (0, 0, 1, 0)
        _VisorSpreadFalloff ("Rim spread falloff (full to, gone at, logistic middle; frame heights; logistic rate)", Vector) = (0, 1, 0, 0)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float2 uv : TEXCOORD0;
        };

        Varyings Vert(uint vertexID : SV_VertexID)
        {
            Varyings output;
            output.positionCS = GetFullScreenTriangleVertexPosition(vertexID);
            output.uv = GetFullScreenTriangleTexCoord(vertexID);
            return output;
        }
        ENDHLSL

        Pass
        {
            Name "VisorFogComposite"

            ZWrite Off
            ZTest Always
            Blend Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 4.5
            #pragma only_renderers d3d11 vulkan metal

            #include "visor-glass-field.hlsl"

            TEXTURE2D(_VisorSource);
            TEXTURE2D(_VisorHalf);
            TEXTURE2D(_VisorQuarter);
            TEXTURE2D(_VisorAmbient);
            TEXTURE2D(_VisorGlow);
            TEXTURE2D(_VisorRimMask);
            TEXTURE2D(_VisorSoftRim);
            TEXTURE2D(_VisorRainHeight);
            TEXTURE2D(_VisorNoiseHi);
            TEXTURE2D(_VisorNoiseMid);
            TEXTURE2D(_VisorNoiseLo);
            TEXTURE2D(_VisorFrost);
            TEXTURE2D(_VisorFogOrderRim);
            TEXTURE2D(_VisorFogOrderSide);
            TEXTURE2D(_VisorFogOrderClear);
            TEXTURE2D(_VisorFogOrderBreath);
            TEXTURE2D(_VisorFogCondensation);
            SAMPLER(sampler_LinearClamp);
            SAMPLER(sampler_TrilinearRepeat);
            SAMPLER(sampler_TrilinearClamp);
            SAMPLER(sampler_TrilinearMirror);

            CBUFFER_START(UnityPerMaterial)
                // Per frame (MaterialPropertyBlock)
                float4 _VisorFogFrame;       // x haze, y FrostFront(frost) 0..1, z strength = VisorFogModel.Strength(Fog Strength), w aspect (width / height)
                float4 _VisorFogFront;       // x ArriveFront(peak), y ClearFront(ClearProgress(peak, haze)), z 1 = arrive along order-side, w 1 = order-side mirrored in u
                float4 _VisorFogHelmet;      // x helmet offset u, y helmet offset v, z helmet scale (sanitised), w ThicknessPhase(fogTime)
                float4 _VisorFogRim;         // x RimShare(hasRim), y CentreThickness (1 without a rim), z RimShadowDarkness(haze, strength) (0 without a rim), w 1 = the glass edge joins rimNear (0 without a rim)
                float4 _VisorFogBloom;       // x BloomFront(bloomSeconds), y 1 = the bloom's order-side mirrored in u, z frost melt 0..1 (VisorFrostMelt.Melt)
                float4 _VisorFogBreath;      // x BreathFront(breathPhase01), y BreathWeight(breathEnvelope)
                float4 _VisorFogBreathRect;  // BreathRect(aspect): u0, v0, width, height in helmet UV
                // Once per material (the models' constants)
                float4 _VisorFogTiling;      // x NoiseHiTiling, y NoiseMidTiling, z NoiseLoTiling, w unused (0)
                float4 _VisorFogWeights;     // x NoiseHiWeight, y NoiseMidWeight, z NoiseLoWeight, w CondensationTiling
                float4 _VisorFogShape;       // x MaxOpacity, y ClearDepth, z BeadClear, w BeadClearGain
                float4 _VisorFogFrontShape;  // x FrontDepth, y FrontEdge, z FrontEdgeOpacity, w FrontRagged
                float4 _VisorFogNoise;       // x NoiseDepth, y NoiseContrast, z FrostedDensity, w FrostedDensityFull
                float4 _VisorFogFrostParams; // x FrostOpacity
                float4 _VisorFogColour;      // x FogGrey, y GreyMix, z NightCap, w GlowGain
                float4 _VisorFogLayer;       // x ThicknessDepth, y BloomOpacity, z ScatterStrength, w WideBlurFull
                float4 _VisorFogRimShape;    // x SoftRimGain, y RimShadowStart, z RimShadowFull, w RimBlur
                float4 _VisorFogGlassEdge;   // x GlassEdgeReach, y GlassEdgeSideGap, z GlassEdgeBottomGap, w GlassEdgeTopGap
                float4 _VisorFogEdge;        // x EdgePeakCover, y EdgeEndCover, z EdgeBendPerSlope, w EdgeHighlight
                float4 _VisorFogEdgeFade;    // x EdgeHighlightScene, y EdgeRimFadeStart, z EdgeRimFadeEnd, w EdgeBendMax
            CBUFFER_END

            // VisorHelmetSpaceModel.HelmetCoordinate on both axes: (screen - 0.5 - offset) / scale + 0.5. The stage sends
            // the scale already sanitised to [MinScale, MaxScale].
            float2 HelmetUv(float2 uv)
            {
                return (uv - 0.5 - _VisorFogHelmet.xy) / _VisorFogHelmet.z + 0.5;
            }

            // VisorFogFrontModel.GlassEdgeNear: how near the edge of the view a helmet-space position is, the glass going
            // on past it. d = Min(Min(u, 1 - u) * aspect + GlassEdgeSideGap, v + GlassEdgeBottomGap, 1 - v +
            // GlassEdgeTopGap) frame heights; (1 - Clamp01(d / GlassEdgeReach))^2.
            float GlassEdgeNear(float2 hUv, float aspect)
            {
                float d = min(min(hUv.x, 1.0 - hUv.x) * aspect + _VisorFogGlassEdge.y,
                    min(hUv.y + _VisorFogGlassEdge.z, 1.0 - hUv.y + _VisorFogGlassEdge.w));
                float t = 1.0 - saturate(d / _VisorFogGlassEdge.x);
                return t * t;
            }

            // VisorFogFrontModel.RimNear(softRim, u, v, aspect): Max(Clamp01(softRim * SoftRimGain), GlassEdgeNear), 1 at
            // the helmet edge and the edges of the view, 0 toward the glass centre; without a rim source (_VisorFogRim.w
            // 0) only the soft rim, VisorFogFrontModel.RimNear(softRim). The one place rimNear is made: every rim term
            // below reads this result.
            float RimNear(float softRim, float2 hUv, float aspect)
            {
                return max(saturate(softRim * _VisorFogRimShape.x), GlassEdgeNear(hUv, aspect) * _VisorFogRim.w);
            }

            // VisorFogModel.Thickness: 1 - ThicknessDepth * (0.5 - 0.5 * cos(2 * PI * (phase01 + Clamp01(noise)))).
            float Thickness(float phase01, float noise)
            {
                return 1.0 - _VisorFogLayer.x * (0.5 - 0.5 * cos(TWO_PI * (phase01 + saturate(noise))));
            }

            // VisorFogFrontModel.ArriveOrder: Clamp01((1 - Clamp01(rimNear)) * share + Clamp01(map) * (1 - share)).
            float ArriveOrder(float rimNear, float map, float share)
            {
                return saturate((1.0 - saturate(rimNear)) * share + saturate(map) * (1.0 - share));
            }

            // VisorFogFrontModel.ClearOrder: Clamp01(Clamp01(rimNear) * share + Clamp01(map) * (1 - share)).
            float ClearOrder(float rimNear, float map, float share)
            {
                return saturate(saturate(rimNear) * share + saturate(map) * (1.0 - share));
            }

            // VisorFogModel.RimThickness: centre + (1 - centre) * Clamp01(rimNear), centre clamped to [0, 1].
            float RimThickness(float rimNear, float centreThickness)
            {
                float centre = saturate(centreThickness);
                return centre + (1.0 - centre) * saturate(rimNear);
            }

            // VisorFogModel.NoiseFactor: 1 - NoiseDepth * (1 - Clamp01((noise - 0.5) * NoiseContrast + 0.5)).
            float NoiseFactor(float noise)
            {
                return 1.0 - _VisorFogNoise.x * (1.0 - saturate((noise - 0.5) * _VisorFogNoise.y + 0.5));
            }

            // VisorFogModel.Opacity: Clamp01(strength * MaxOpacity * Clamp01(amount) * NoiseFactor(noise)); the stage
            // sends the strength already clamped by VisorFogModel.Strength.
            float Opacity(float amount, float noise, float strength)
            {
                return saturate(strength * _VisorFogShape.x * saturate(amount) * NoiseFactor(noise));
            }

            // VisorFogFrontModel.SideU: mirrored ? 1 - u : u.
            float SideU(float u, float mirrored)
            {
                return mirrored > 0.5 ? 1.0 - u : u;
            }

            // VisorFogFrontModel.RaggedOrder: (Clamp01(order) + FrontRagged * Clamp01(noise)) / (1 + FrontRagged).
            float RaggedOrder(float order, float noise)
            {
                return (saturate(order) + _VisorFogFrontShape.w * saturate(noise)) / (1.0 + _VisorFogFrontShape.w);
            }

            // VisorFogFrontModel.Arrived: x = front - order;
            // SmoothStep(0, FrontEdge, x) * Lerp(FrontEdgeOpacity, 1, SmoothStep(0, FrontDepth, x)).
            float Arrived(float front, float order)
            {
                float x = front - order;
                return smoothstep(0.0, _VisorFogFrontShape.y, x)
                    * lerp(_VisorFogFrontShape.z, 1.0, smoothstep(0.0, _VisorFogFrontShape.x, x));
            }

            // VisorFogFrontModel.Cleared: SmoothStep(0, ClearDepth, front - order).
            float Cleared(float clearFront, float order)
            {
                return smoothstep(0.0, _VisorFogShape.y, clearFront - order);
            }

            // VisorFogFrontModel.Amount: Arrived(arriveFront, RaggedOrder(arriveOrder, noise))
            // * (1 - Cleared(clearFront, RaggedOrder(clearOrder, 1 - noise))).
            float Amount(float arriveFront, float clearFront, float arriveOrder, float clearOrder, float noise)
            {
                return Arrived(arriveFront, RaggedOrder(arriveOrder, noise))
                    * (1.0 - Cleared(clearFront, RaggedOrder(clearOrder, 1.0 - noise)));
            }

            // VisorFogBeadModel.Wipe: BeadClear * Clamp01(rainHeight * BeadClearGain).
            float Wipe(float rainHeight)
            {
                return _VisorFogShape.z * saturate(rainHeight * _VisorFogShape.w);
            }

            // VisorFogModel.LiveCover: Clamp01(strength * Clamp01(amount)), the live fog before the grain and the
            // thickness change; the stage sends the strength already clamped by VisorFogModel.Strength.
            float LiveCover(float amount, float strength)
            {
                return saturate(strength * saturate(amount));
            }

            // VisorFogModel.Join: the screen blend 1 - (1 - a) * (1 - b) * (1 - c), each clamped to [0, 1]; the cover and
            // the density join the live fog with the bloom and the breath alike.
            float Join(float a, float b, float c)
            {
                return 1.0 - (1.0 - saturate(a)) * (1.0 - saturate(b)) * (1.0 - saturate(c));
            }

            // VisorFogFrontModel.WetEdge: SmoothStep(0, EdgePeakCover, cover) * (1 - SmoothStep(EdgePeakCover,
            // EdgeEndCover, cover)) * Min(1, strength); 0 at cover 0.
            float WetEdge(float cover, float strength)
            {
                return smoothstep(0.0, _VisorFogEdge.x, cover) * (1.0 - smoothstep(_VisorFogEdge.x, _VisorFogEdge.y, cover))
                    * min(1.0, strength);
            }

            // VisorFogFrontModel.EdgeRimFade: 1 - SmoothStep(EdgeRimFadeStart, EdgeRimFadeEnd, rimNear).
            float EdgeRimFade(float rimNear)
            {
                return 1.0 - smoothstep(_VisorFogEdgeFade.y, _VisorFogEdgeFade.z, rimNear);
            }

            // VisorFogModel.Scatter: ScatterStrength * Clamp01(cover) * Min(1, strength).
            float Scatter(float cover, float strength)
            {
                return _VisorFogLayer.z * saturate(cover) * min(1.0, strength);
            }

            // VisorFogModel.BlurCover: Clamp01(Clamp01(cover) * (1 + RimBlur * Clamp01(rimNear))).
            float BlurCover(float cover, float rimNear)
            {
                return saturate(saturate(cover) * (1.0 + _VisorFogRimShape.w * saturate(rimNear)));
            }

            // VisorFogModel.BlurWeight (the near blur): SmoothStep(FrostedDensity, FrostedDensityFull, blurCover).
            float BlurWeight(float blurCover)
            {
                return smoothstep(_VisorFogNoise.z, _VisorFogNoise.w, blurCover);
            }

            // VisorFogModel.WideBlurWeight: SmoothStep(FrostedDensityFull, WideBlurFull, blurCover).
            float WideBlurWeight(float blurCover)
            {
                return smoothstep(_VisorFogNoise.w, _VisorFogLayer.w, blurCover);
            }

            // VisorFogModel.RimShadow: SmoothStep(RimShadowStart, RimShadowFull, rimNear).
            float RimShadow(float rimNear)
            {
                return smoothstep(_VisorFogRimShape.y, _VisorFogRimShape.z, rimNear);
            }

            // The cover's gradient in cover per frame height (+x right, +y up). ddx and ddy step one pixel along the
            // target; dividing by uv's own step gives each axis per UV unit with the right sign on every renderer, and x
            // over the aspect turns UV into frame heights (u spans the aspect, v one frame height).
            float2 CoverGradient(float cover, float2 uv, float aspect)
            {
                return float2(ddx(cover) / (ddx(uv.x) * aspect), ddy(cover) / ddy(uv.y));
            }

            // VisorFogFrontModel.EdgeBend: the scene read offset (frame heights) up the cover's slope,
            // gradient / slope * Min(slope * EdgeBendPerSlope, EdgeBendMax) * Clamp01(band) * Clamp01(rimFade), slope =
            // length(gradient). Written as gradient * Min(EdgeBendPerSlope, EdgeBendMax / slope) with the slope floored
            // at 1e-10, so nothing is normalised and a zero gradient gives exactly (0, 0).
            float2 EdgeBend(float2 gradient, float band, float rimFade)
            {
                float perSlope = min(_VisorFogEdge.z, _VisorFogEdgeFade.w * rsqrt(max(dot(gradient, gradient), 1e-20)));
                return gradient * perSlope * saturate(band) * saturate(rimFade);
            }

            float3 Level(TEXTURE2D_PARAM(level, levelSampler), float2 uv)
            {
                return SAMPLE_TEXTURE2D_LOD(level, levelSampler, uv, 0).rgb;
            }

            float Tile(TEXTURE2D_PARAM(tile, tileSampler), float2 uv)
            {
                return SAMPLE_TEXTURE2D(tile, tileSampler, uv).r;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.uv;
                float frostFront = _VisorFogFrame.y;
                float strength = _VisorFogFrame.z;
                float aspect = _VisorFogFrame.w;

                // Helmet space, riding the helmet's sway: the authored maps, the grain, the breath rect and the glass edge
                // sit on the glass.
                float2 hUv = HelmetUv(VisorRigHelmetUv(uv));
                VisorGlass glass = VisorGlassAt(uv);
                float2 dUv = VisorGlassWarp(glass, hUv); // helmet space on the curved glass: the frost and the rain height read here
                float2 hUvH = float2(hUv.x * aspect, hUv.y); // square tiles: tiling counts per frame height

                // The helmet: the live rim (1 on the helmet, averaged along its edge inside the lip band) and how near its
                // edge or the edge of the view this pixel is.
                float rim = VisorRimMaskAt(TEXTURE2D_ARGS(_VisorRimMask, sampler_LinearClamp), glass, uv);
                float rimNear = RimNear(SAMPLE_TEXTURE2D_LOD(_VisorSoftRim, sampler_LinearClamp, uv, 0).r, hUv, aspect);

                // The grain: still in helmet space, no clock.
                float n = _VisorFogWeights.x * Tile(TEXTURE2D_ARGS(_VisorNoiseHi, sampler_TrilinearRepeat), hUvH * _VisorFogTiling.x)
                    + _VisorFogWeights.y * Tile(TEXTURE2D_ARGS(_VisorNoiseMid, sampler_TrilinearRepeat), hUvH * _VisorFogTiling.y)
                    + _VisorFogWeights.z * Tile(TEXTURE2D_ARGS(_VisorNoiseLo, sampler_TrilinearRepeat), hUvH * _VisorFogTiling.z);
                float thick = Thickness(_VisorFogHelmet.w, n);

                // Weather and steam fog: the shape from the live rim, the character from the authored maps. One arrive
                // map per frame by a uniform branch; its gradients are taken outside the branch.
                bool steam = _VisorFogFront.z > 0.5;
                float2 arriveUv = float2(steam ? SideU(hUv.x, _VisorFogFront.w) : hUv.x, hUv.y);
                float2 arriveDx = ddx(arriveUv);
                float2 arriveDy = ddy(arriveUv);
                float mapIn;
                [branch] if (steam)
                    mapIn = SAMPLE_TEXTURE2D_GRAD(_VisorFogOrderSide, sampler_TrilinearClamp, arriveUv, arriveDx, arriveDy).r;
                else
                    mapIn = SAMPLE_TEXTURE2D_GRAD(_VisorFogOrderRim, sampler_TrilinearClamp, arriveUv, arriveDx, arriveDy).r;
                float orderIn = steam ? mapIn : ArriveOrder(rimNear, mapIn, _VisorFogRim.x);
                float orderOut = ClearOrder(rimNear, SAMPLE_TEXTURE2D(_VisorFogOrderClear, sampler_TrilinearClamp, hUv).r, _VisorFogRim.x);
                float amount = Amount(_VisorFogFront.x, _VisorFogFront.y, orderIn, orderOut, n);
                float liveCover = LiveCover(amount, strength);
                float live = Opacity(amount * thick * RimThickness(rimNear, _VisorFogRim.y), n, strength);

                // The steam bloom: one read of order-side with the bloom's own mirror, while its front is out.
                float2 bloomUv = float2(SideU(hUv.x, _VisorFogBloom.y), hUv.y);
                float2 bloomDx = ddx(bloomUv);
                float2 bloomDy = ddy(bloomUv);
                float bloom = 0.0;
                [branch] if (_VisorFogBloom.x > 0.0)
                {
                    float bloomOrder = SAMPLE_TEXTURE2D_GRAD(_VisorFogOrderSide, sampler_TrilinearClamp, bloomUv, bloomDx, bloomDy).r;
                    bloom = saturate(strength * _VisorFogLayer.y * Arrived(_VisorFogBloom.x, RaggedOrder(bloomOrder, n)));
                }

                // The breath: order-breath inside its rect, not ragged, while its front is out.
                float2 cell = (hUv - _VisorFogBreathRect.xy) / _VisorFogBreathRect.zw;
                float2 cellDx = ddx(cell);
                float2 cellDy = ddy(cell);
                float breath = 0.0;
                [branch] if (_VisorFogBreath.x > 0.0)
                {
                    [branch] if (all(cell >= 0.0) && all(cell <= 1.0))
                    {
                        float breathOrder = SAMPLE_TEXTURE2D_GRAD(_VisorFogOrderBreath, sampler_TrilinearClamp, cell, cellDx, cellDy).r;
                        breath = saturate(strength * _VisorFogBreath.y * Arrived(_VisorFogBreath.x, breathOrder));
                    }
                }

                // Screen blend of the three, before the grain (cover: the front, the wet band and the blur) and after it
                // (density: the colour layer); beads and their trails wipe both (through the glass warp, the rain
                // composite's own read of the height map: the wiped spots follow the helmet and line up with the drops).
                float keep = 1.0 - Wipe(SAMPLE_TEXTURE2D_LOD(_VisorRainHeight, sampler_LinearClamp, dUv, 0).r);
                float cover = Join(liveCover, bloom, breath) * keep;
                float density = Join(live, bloom, breath) * keep;

                // Frost: feather crystals rooted on the rim grow root to tip as the front rises, and lose their tips first as
                // it falls. One read of the frost crystals map through the glass warp (the helmet space squeezed toward the
                // frame, so the ice follows the curve) through the Mirror sampler; while the frost
                // melts the read drops up to two mips (the fine shape goes, a wet blur stays), the ice edge softens and the
                // white thins. Fog Strength stacks layers of the same ice (never opaque). At front 0 the ice is 0, and with
                // it every frost term below (pow(1, strength) is 1).
                float melt = saturate(_VisorFogBloom.z);
                float2 f = SAMPLE_TEXTURE2D_BIAS(_VisorFrost, sampler_TrilinearMirror, dUv, melt * 2.0).rg;
                float order = saturate((1.0 - rimNear) * 0.25 + f.g * 0.75);
                float edge = lerp(0.06, 0.22, melt);
                float ice = smoothstep(0.0, edge, frostFront * (1.0 + edge) - order);
                float body = ice * f.r;
                float layer = _VisorFogFrostParams.x * (body > 0.0 ? pow(body, 0.60) : 0.0) * (1.0 - 0.45 * melt);
                float frostAmount = 1.0 - pow(1.0 - layer, strength);
                float ridge = saturate(body * 1.6 - 0.6);
                ridge = ridge * ridge * (1.0 - 0.6 * melt);
                float veil = max(density, frostAmount); // the layer over the view: the scatter and the rim shadow

                // The wet edge and the droplet scatter: the scene is read at an offset in frame heights (x over the
                // aspect for UV), faded out toward the helmet so its pixels stay where they are.
                float band = WetEdge(cover, strength);
                float fade = EdgeRimFade(rimNear);
                float2 grain = SAMPLE_TEXTURE2D(_VisorFogCondensation, sampler_TrilinearRepeat, hUvH * _VisorFogWeights.w).rg * 2.0 - 1.0;
                // Facets of the ice catch the light where the droplet grain faces it; none while the frost melts.
                // The light is the shared key light: the facet whose grain (tilted toward the frame by the glass, flat on flat
                // glass) faces the key direction in the screen plane catches it, tinted by the key colour.
                float2 keyXy = VisorKeyDirection().xy;
                float2 keyDir = keyXy / max(length(keyXy), 0.35);
                float sparkle = 1.1 * pow(saturate(dot(grain - VisorGlassNormal(glass).xy, keyDir)), 9.0) * body * (1.0 - melt);
                float2 offset = (EdgeBend(CoverGradient(cover, uv, aspect), band, fade) + grain * Scatter(veil, strength) * fade)
                    * VisorGlassBend(glass);
                float2 uv2 = uv + float2(offset.x / aspect, offset.y);

                float4 source = SAMPLE_TEXTURE2D_LOD(_VisorSource, sampler_LinearClamp, uv2, 0);
                float3 halfBlur = Level(TEXTURE2D_ARGS(_VisorHalf, sampler_LinearClamp), uv2); // "half" is an HLSL type
                float3 quarterBlur = Level(TEXTURE2D_ARGS(_VisorQuarter, sampler_LinearClamp), uv2);
                float3 ambient = Level(TEXTURE2D_ARGS(_VisorAmbient, sampler_LinearClamp), uv);
                float3 glow = Level(TEXTURE2D_ARGS(_VisorGlow, sampler_LinearClamp), uv);

                // Frosted see-through, more blurred toward the rim: sharp to half blur over the frosted range, then on
                // to the quarter blur. Ice blurs the view as fog 1.6 times as dense would.
                float blurCover = BlurCover(max(cover, saturate(frostAmount * 1.6)), rimNear);
                float3 blurred = lerp(halfBlur, quarterBlur, WideBlurWeight(blurCover));
                float3 base = lerp(source.rgb, blurred, BlurWeight(blurCover));

                // Night rule: the fog takes the ambient light toward grey but is never brighter than ambient * NightCap + glow.
                float3 cap = ambient * _VisorFogColour.z + glow;
                float3 fogColour = min(lerp(ambient, _VisorFogColour.xxx, _VisorFogColour.y), cap);
                float3 colour = lerp(base, fogColour, density) + glow * density * _VisorFogColour.w;
                // Ice catches the light: up to 1.45 x the fog's night cap, a ridge a quarter brighter again, and a facet adds
                // the cap; all of it follows the cap, so a black room gives black ice.
                float3 frostColour = min(max(fogColour, quarterBlur) * 1.45, cap * 1.45) * (1.0 + 0.25 * ridge);
                colour = lerp(colour, frostColour, frostAmount) + sparkle * VisorKeyColour() * cap;

                // VisorFogFrontModel.EdgeLight: the wet edge catches light, some of the blurred scene and all of the glow.
                colour += band * _VisorFogEdge.w * (_VisorFogEdgeFade.x * quarterBlur + glow) * fade;

                // Nothing on the helmet. Where rimNear is at or above EdgeRimFadeEnd, fade and the offset are 0, so uv2
                // is uv; on a helmet pixel (rim 1) the line below then returns that plain read; no second source read.
                // On the vanilla helmet at rest a simulation found that true of every rim-1 pixel; it is not enforced
                // for other shapes (rim and rimNear are read independently), and on a thin helmet feature the soft rim
                // barely resolves a helmet pixel can show the scene read at the offset position (displaced by at most
                // the bound below) instead of the plain read. The offset is the wet edge bend plus the droplet scatter,
                // both scaled by fade; nothing checks where uv2 lands. On the vanilla helmet at rest (simulation, not
                // enforced by the code), a glass pixel touching the helmet where the band is resolved reads rimNear
                // about 0.88, above EdgeRimFadeEnd, so its offset is 0. Where a touching pixel's joined rimNear
                // (soft rim and glass edge) is under EdgeRimFadeEnd, part of the offset is left and that pixel can read
                // helmet colour from beside it: thin helmet features away from a frame edge, where both terms are low.
                // The bound for any helmet shape is EdgeBendMax plus ScatterStrength (a unit grain) frame heights,
                // reached only where rimNear is at or under EdgeRimFadeStart. On the vanilla helmet at rest (the live
                // mask at 860 x 520) a simulation, on that one mask with an approximate (circular, not the bilinear
                // square) footprint, put it at about a tenth of a pixel on a few dozen touching pixels; a simulation,
                // not a guarantee. Accepted in interface 2.3; if a fringe shows, a second soft rim channel carrying the
                // un-blurred spread would restore a hard guarantee at no extra read.
                colour = lerp(source.rgb, colour, 1.0 - rim);

                // The rim darkens fogged glass near it: by RimShadow(rimNear) times the darkness, scaled by the veil, and
                // not at all on the helmet itself (1 - rim).
                colour *= 1.0 - RimShadow(rimNear) * _VisorFogRim.z * veil * (1.0 - rim);

                return float4(colour, source.a);
            }
            ENDHLSL
        }

        // The rim spread: each pixel takes the largest of a disc of source taps, each weighted by its distance (1 up to
        // _VisorSpreadFalloff.x frame heights, falling linearly to 0 at .y; with a rate .w above 0, times a logistic that
        // is one half at .z frame heights). A plain blur of the live silhouette follows its thickness (the top band is
        // 21 mask rows at the centre, 2 near the sides); the largest tap does not, so the soft rim on the glass next to
        // the helmet is the same along the whole band. Taps sit one step apart on a square grid (taps per side each way),
        // read bilinearly at LOD 0; with a step of one source texel some tap lands where both of its bilinear rows are
        // inside a 2-texel band, so no 2-texel band is ever skipped.
        // Reads per pixel: one per tap inside the disc.
        Pass
        {
            Name "VisorFogRimSpread"

            ZWrite Off
            ZTest Always
            Blend Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 4.5
            #pragma only_renderers d3d11 vulkan metal

            TEXTURE2D(_VisorSource);
            SAMPLER(sampler_LinearClamp);

            CBUFFER_START(VisorFogRimSpread)
                float4 _VisorSpreadStep;    // xy tap step in source UV (u, v), z tap step in frame heights, w taps per side
                float4 _VisorSpreadFalloff; // x frame heights up to which a tap counts in full, y frame heights at which it no longer counts, z frame heights where the logistic is one half, w logistic rate per frame height (0 = no logistic)
            CBUFFER_END

            // How much a tap this far away (frame heights) counts: 1 up to the full distance, then linearly to 0; with a
            // rate above 0, times 1 / (1 + exp((distance - middle) * rate)). At rate 0 the logistic (one half) is
            // computed and discarded by the select.
            float SpreadWeight(float distance)
            {
                float taper = distance <= _VisorSpreadFalloff.x ? 1.0
                    : saturate((_VisorSpreadFalloff.y - distance) / (_VisorSpreadFalloff.y - _VisorSpreadFalloff.x));
                float logistic = 1.0 / (1.0 + exp((distance - _VisorSpreadFalloff.z) * _VisorSpreadFalloff.w));
                return _VisorSpreadFalloff.w > 0.0 ? taper * logistic : taper;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                int taps = (int)_VisorSpreadStep.w;
                float spread = 0.0;
                [loop] for (int j = -taps; j <= taps; j++)
                {
                    [loop] for (int i = -taps; i <= taps; i++)
                    {
                        float2 tap = float2(i, j);
                        float weight = SpreadWeight(length(tap) * _VisorSpreadStep.z);
                        [branch] if (weight > 0.0)
                        {
                            float source = SAMPLE_TEXTURE2D_LOD(_VisorSource, sampler_LinearClamp, input.uv + tap * _VisorSpreadStep.xy, 0).r;
                            spread = max(spread, weight * source);
                        }
                    }
                }
                return float4(spread, spread, spread, spread);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
