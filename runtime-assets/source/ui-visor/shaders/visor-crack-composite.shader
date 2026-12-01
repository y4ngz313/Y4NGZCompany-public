// #1789 W5-C, #1882 R6-C, R10: the visor crack composite of the Y4NGZUI visor post-process (VisorCrackStage). The stage draws
// it with HDUtils.DrawFullScreen (DrawProcedural, 3 vertices, no mesh), so the vertex stage builds the triangle from
// SV_VertexID. One pass (index 0), no keywords: the variant set is exactly one program per graphics API.
// The look is "The rule" block of the R6-CT crack proposal (crack-proposal.md rev 2, the mock's Cracks.composite) line
// for line: one crack pattern from one impact point, fixed on the helmet. The front (0..3) says how far the cracks have
// run; a crack that is there draws as a dark hairline with light runs where its face meets the key light, the view bends
// beside it, freed plates shift the view behind them, and the break adds a flash, a plate overshoot and a crushed middle.
// The glass is curved (visor-glass-field.hlsl) and sways with the helmet: the crack web, the plates, the twist and the
// impact distance are read at the pixel's place on the helmet at rest (VisorRigHelmetUv, then the stage's helmet uv)
// through the glass warp (VisorGlassWarp), so cracks ride the sway and foreshorten toward the frame; the rim mask and the
// source stay at screen uv. The refraction offset grows toward the frame (VisorGlassBend). The key light is the scene key
// light (VisorKeyDirection, VisorKeyColour); the glass's own tilt toward the frame (VisorGlassNormal's lean mirrored, as
// the rain's) joins the plate slope in the facet light and scales the glint, so cracks where the glass faces the light
// catch more. On flat glass with the helmet at rest (a black field, _Y4HelmetRig 0) the output is the flat-glass look.
// Inputs: _VisorSource (the frame, read at uv * _VisorSourceScale.xy), _VisorSourceTexel (xy 1 / frame size; y is px,
// one stage pixel in frame heights), _VisorRimMask (red 1 on the helmet), _CrackWeb (R distance to the nearest crack /
// DMAX, G arrival front / 3; linear, Clamp), _CrackPlates (RG plate tilt, 0.5 flat; B release front / 3; linear, Clamp),
// _CrackFront (front, flash, shard, tip: VisorCrackModel.Sample), _CrackHelmet (offset u, offset v, scale, aspect; the
// offsets and the scale sanitised by VisorHelmetSpaceModel); the glass field and the key light are the _VisorGlass*,
// _VisorKey* globals the pass sets.
// Reads per pixel, 12 plus the glass field's: (1) source at uv; (2) web at LOD 0; (3) plates, trilinear; (4) rim at the
// bent read (turn); (5) source at the bent read (behind); (6..11) source at the six light taps; (12) rim at uv. Inside the
// lip band each rim read is VisorRimMaskAt's (2, or 2 more than its edge reads at the edge itself). At identity only (1).
// Identity: with front 0 and flash 0 (VisorCrackLook.Rest) a uniform branch returns the source read at uv, alpha
// included, so the output is the source exactly; the derivatives below it stay in uniform control flow.
// Light: a crack's light is the mean luma of the pixel and six source taps (three 0.07 and three 0.21 frame heights
// away), times 1.9, with no extra dim cut: all black within 0.21 frame heights gives a black crack.
// Every source and rim read off uv goes through CrackClampUv (half a source texel inside the frame); alpha is the
// source's. Properties are set through a MaterialPropertyBlock (the two crack maps on the material). Every Vector is a
// Vector, not a Color, so linear colour space passes it unchanged.
Shader "Hidden/Y4NGZ/Visor/CrackComposite"
{
    Properties
    {
        [NoScaleOffset] _VisorSource ("Source", 2D) = "black" {}
        _VisorSourceScale ("Source UV Scale (xy)", Vector) = (1, 1, 0, 0)
        _VisorSourceTexel ("Source Texel (1/w, 1/h, w, h)", Vector) = (1, 1, 1, 1)
        [NoScaleOffset] _VisorRimMask ("Rim Mask (r)", 2D) = "black" {}
        // White reads as no crack (distance DMAX, arrival 3) and a plate never freed (release 3): clean glass.
        [NoScaleOffset] _CrackWeb ("Crack Web (r distance / DMAX, g arrival / 3)", 2D) = "white" {}
        [NoScaleOffset] _CrackPlates ("Crack Plates (rg tilt, b release / 3)", 2D) = "white" {}
        _CrackFront ("Front (front, flash, shard, tip)", Vector) = (0, 0, 1, 0)
        _CrackHelmet ("Helmet (offset u, offset v, scale, aspect)", Vector) = (0, 0, 1, 1)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" }

        Pass
        {
            Name "VisorCrackComposite"

            ZWrite Off
            ZTest Always
            Blend Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 4.5
            #pragma only_renderers d3d11 vulkan metal

            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
            #include "visor-glass-field.hlsl"

            TEXTURE2D(_VisorSource);
            TEXTURE2D(_VisorRimMask);
            TEXTURE2D(_CrackWeb);
            TEXTURE2D(_CrackPlates);
            SAMPLER(sampler_LinearClamp);
            SAMPLER(sampler_TrilinearClamp);

            CBUFFER_START(UnityPerMaterial)
                float4 _VisorSourceScale;   // xy the source's UV scale
                float4 _VisorSourceTexel;   // xy 1 / frame size, zw frame size
                float4 _CrackFront;         // x front 0..3, y flash 0..1, z shard 1..1.9, w tip 0..1
                float4 _CrackHelmet;        // x offset u, y offset v, z scale (all sanitised), w aspect (width / height)
            CBUFFER_END

            // The proposal's constants (crackmock.py names). Lengths are frame heights; the front runs 0..3.
            static const float2 CrackImpact = float2(0.70, 0.655);   // IMPACT, in huv (x times aspect in h)
            static const float CrackMargin = 1.2;                     // MARGIN: the maps cover 1.2 times the view
            static const float CrackDMax = 0.020;                     // DMAX: the web's distance reach
            static const float CrackArriveSoft = 0.035;               // ARRIVE_SOFT
            static const float CrackCoreHalf = 0.00154;               // CORE_HALF
            static const float CrackCorePixels = 0.8;                 // CORE_PIXELS
            static const float CrackHaloLen = 0.0030;                 // HALO_LEN
            static const float CrackHaloGain = 0.22;                  // HALO_GAIN
            static const float CrackLineDark = 0.62;                  // LINE_DARK
            static const float CrackLineBase = 0.08;                  // LINE_BASE
            static const float CrackWebBase = 0.55;                   // WEB_BASE
            static const float CrackLineGlint = 3.0;                  // LINE_GLINT
            static const float CrackGlintPower = 2.2;                 // GLINT_POWER
            static const float CrackTwistTurns = 2.4;                 // TWIST
            static const float CrackKeyTurn = 3.0;                    // KEY_TURN
            static const float CrackLineBend = 0.0030;                // LINE_BEND
            static const float CrackLineBendReach = 0.0030;           // LINE_BEND_REACH
            static const float CrackPlateBend = 0.0085;               // PLATE_BEND
            static const float CrackPlateSoft = 0.06;                 // PLATE_SOFT
            static const float CrackFacetGain = 0.22;                 // FACET_GAIN
            static const float CrackFacetPower = 14.0;                // FACET_POWER
            static const float CrackFacetSlope = 1.6;                 // FACET_SLOPE
            static const float CrackPlateHaze = 0.10;                 // PLATE_HAZE
            static const float CrackTipFrom = 0.012;                  // TIP_FROM
            static const float CrackTipTo = 0.11;                     // TIP_TO
            static const float CrackTipGain = 2.2;                    // TIP_GAIN
            static const float CrackTipLen = 0.0028;                  // TIP_LEN
            static const float CrackFlashLine = 1.6;                  // FLASH_LINE
            static const float CrackFlashLen = 0.0040;                // FLASH_LEN
            static const float CrackFlashVeil = 0.40;                 // FLASH_VEIL
            static const float CrackFlashReach = 0.30;                // FLASH_REACH
            static const float CrackBruiseGain = 0.55;                // BRUISE_GAIN
            static const float CrackBruiseReach = 0.030;              // BRUISE_REACH
            static const float CrackBruiseDark = 0.45;                // BRUISE_DARK
            static const float CrackLightGain = 1.9;                  // LIGHT_GAIN
            static const float3 CrackWhite = float3(0.90, 0.95, 1.0); // WHITE
            static const float3 CrackLumaWeights = float3(0.2126, 0.7152, 0.0722); // LUMA
            // How much the glass's tilt toward the key light scales the glint: 1 + gain * dot(tilt, key.xy), kept above 0.
            static const float CrackGlassGlint = 1.0;
            // n's guard (X1 departure 1): |n| <= 1, exactly (0, 0) where d is flat, never NaN.
            static const float CrackSlopeFloor = 1e-6;
            // taps = 0.07 * (cos, sin)(90, 210, 330 deg) and 0.21 * (cos, sin)(30, 150, 270 deg) (LIGHT_TAPS).
            static const float2 CrackTapNear90 = float2(0.0, 0.07);
            static const float2 CrackTapNear210 = float2(-0.0606217783, -0.035);
            static const float2 CrackTapNear330 = float2(0.0606217783, -0.035);
            static const float2 CrackTapFar30 = float2(0.1818653348, 0.105);
            static const float2 CrackTapFar150 = float2(-0.1818653348, 0.105);
            static const float2 CrackTapFar270 = float2(0.0, -0.21);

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

            // Proposal "Units": huv = (uv - 0.5 - offset) / scale + 0.5, the fog and rain shaders' HelmetUv
            // (VisorHelmetSpaceModel.HelmetCoordinate). The stage sends the offset and the scale already sanitised.
            float2 CrackHelmetUv(float2 uv)
            {
                return (uv - 0.5 - _CrackHelmet.xy) / _CrackHelmet.z + 0.5;
            }

            // Proposal "Units": muv = (huv - 0.5) / 1.2 + 0.5.
            float2 CrackMapUv(float2 huv)
            {
                return (huv - 0.5) / CrackMargin + 0.5;
            }

            // Proposal "Units": inside = 1 where muv is within 0..1 on both axes, else 0.
            float CrackInside(float2 muv)
            {
                float2 within = step(0.0, muv) * step(muv, 1.0);
                return within.x * within.y;
            }

            // Proposal "Units": toUv(v) = (v.x / aspect, v.y).
            float2 CrackToUv(float2 v)
            {
                return float2(v.x / _CrackHelmet.w, v.y);
            }

            // Proposal "Units": clampUv, a frame uv kept half a source texel inside the frame, so a tap never reads past
            // its edge.
            float2 CrackClampUv(float2 uv)
            {
                float2 halfTexel = 0.5 * _VisorSourceTexel.xy;
                return clamp(uv, halfTexel, 1.0 - halfTexel);
            }

            // Proposal "source(...)": the frame at a frame uv, through the source's UV scale.
            float4 CrackSampleSource(float2 uv)
            {
                return SAMPLE_TEXTURE2D_LOD(_VisorSource, sampler_LinearClamp, uv * _VisorSourceScale.xy, 0);
            }

            // Proposal "rim(...)": the rim mask at a frame uv, 1 on the helmet, for the pixel with glass `glass`; inside the
            // lip band averaged along the helmet's edge (VisorRimMaskAt), so the half-size mask's raster steps do not show
            // where a crack meets the helmet.
            float CrackRim(VisorGlass glass, float2 uv)
            {
                return VisorRimMaskAt(TEXTURE2D_ARGS(_VisorRimMask, sampler_LinearClamp), glass, uv);
            }

            // Proposal "luma(...)".
            float CrackLuma(float3 rgb)
            {
                return dot(rgb, CrackLumaWeights);
            }

            // Proposal: lum's tap term, luma(source(clampUv(uv + toUv(tap)))).
            float CrackTapLuma(float2 uv, float2 tap)
            {
                return CrackLuma(CrackSampleSource(CrackClampUv(uv + CrackToUv(tap))).rgb);
            }

            // Proposal: g = (ddx(d) / (ddx(uv.x) * aspect), ddy(d) / ddy(uv.y)), the fog shader's CoverGradient: d per
            // frame height, +x right, +y up, the right sign on every renderer.
            float2 CrackGradient(float d, float2 uv, float aspect)
            {
                return float2(ddx(d) / (ddx(uv.x) * aspect), ddy(d) / ddy(uv.y));
            }

            // Proposal: twist = sin(19 * h.x + 1.7 * sin(13 * h.y)) * cos(15.2 * h.y - 1.3 * sin(14.3 * h.x)).
            float CrackTwist(float2 h)
            {
                return sin(19.0 * h.x + 1.7 * sin(13.0 * h.y)) * cos(15.2 * h.y - 1.3 * sin(14.3 * h.x));
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.uv;
                float4 source = CrackSampleSource(uv);                                          // read 1: source(uv)

                // Clear glass (front 0, flash 0): the source exactly. A uniform branch (constants only).
                [branch] if (_CrackFront.x <= 0.0 && _CrackFront.y <= 0.0)
                    return source;

                float front = _CrackFront.x;
                float flash = _CrackFront.y;
                float shard = _CrackFront.z;
                float tip = _CrackFront.w;
                float scale = _CrackHelmet.z;
                float aspect = _CrackHelmet.w;
                float px = _VisorSourceTexel.y;
                float3 key = VisorKeyDirection();
                float3 keyColour = VisorKeyColour();

                float2 huv = CrackHelmetUv(VisorRigHelmetUv(uv));
                // The glass's tilt toward the frame at this pixel (0 where the glass is flat), and the helmet uv the crack
                // maps are read at.
                VisorGlass glass = VisorGlassAt(uv);
                float2 glassTilt = -VisorGlassNormal(glass).xy;
                float2 dUv = VisorGlassWarp(glass, huv);
                float2 h = float2(dUv.x * aspect, dUv.y);
                float2 muv = CrackMapUv(dUv);
                float inside = CrackInside(muv);

                // web    = tex(_CrackWeb, muv, mip 0)
                float2 web = SAMPLE_TEXTURE2D_LOD(_CrackWeb, sampler_LinearClamp, muv, 0).rg;           // read 2
                // plates = tex(_CrackPlates, muv)
                float3 plates = SAMPLE_TEXTURE2D(_CrackPlates, sampler_TrilinearClamp, muv).rgb;         // read 3

                // age    = front - web.g * 3
                float age = front - web.g * 3.0;
                // on     = smoothstep(0, 0.035, age) * inside
                float on = smoothstep(0.0, CrackArriveSoft, age) * inside;
                // d      = 0.020 * scale * (1 - on * (1 - web.r))
                float d = CrackDMax * scale * (1.0 - on * (1.0 - web.r));
                // core   = on * exp(-(d / max(0.00154 * scale, 0.8 * px))^2)
                float coreReach = d / max(CrackCoreHalf * scale, CrackCorePixels * px);
                float core = on * exp(-coreReach * coreReach);
                // halo   = on * exp(-d / 0.0030)
                float halo = on * exp(-d / CrackHaloLen);

                // freed  = smoothstep(0, 0.06, front - plates.b * 3) * inside
                float freed = smoothstep(0.0, CrackPlateSoft, front - plates.b * 3.0) * inside;
                // tilt   = (plates.rg * 2 - 1) * freed * shard
                float2 tilt = (plates.rg * 2.0 - 1.0) * freed * shard;

                // g      = (ddx(d) / (ddx(uv.x) * aspect), ddy(d) / ddy(uv.y))
                float2 g = CrackGradient(d, uv, aspect);
                // n      = g * rsqrt(max(dot(g, g), 1e-6))
                float2 n = g * rsqrt(max(dot(g, g), CrackSlopeFloor));
                // groove = 0.0030 * 2.33 * (d / 0.0030) * exp(-(d / 0.0030)^2) * on
                float grooveReach = d / CrackLineBendReach;
                float groove = CrackLineBend * 2.33 * grooveReach * exp(-grooveReach * grooveReach) * on;
                // bend   = tilt * 0.0085 + n * groove
                // (the glass bends the view more toward the frame)
                float2 bend = (tilt * CrackPlateBend + n * groove) * VisorGlassBend(glass);
                // turn   = 1 - 2 * rim(clampUv(uv + toUv(bend)))
                float2 o = CrackToUv(bend);
                float turn = 1.0 - 2.0 * CrackRim(glass, CrackClampUv(uv + o));                         // read 4
                // behind = source(clampUv(uv + toUv(bend * turn)))
                float3 behind = CrackSampleSource(CrackClampUv(uv + o * turn)).rgb;                      // read 5

                // lum    = (luma(source(uv)) + sum of luma(source(clampUv(uv + toUv(tap))))) / 7
                float lum = CrackLuma(source.rgb);
                lum += CrackTapLuma(uv, CrackTapNear90);                                                 // read 6
                lum += CrackTapLuma(uv, CrackTapNear210);                                                // read 7
                lum += CrackTapLuma(uv, CrackTapNear330);                                                // read 8
                lum += CrackTapLuma(uv, CrackTapFar30);                                                  // read 9
                lum += CrackTapLuma(uv, CrackTapFar150);                                                 // read 10
                lum += CrackTapLuma(uv, CrackTapFar270);                                                 // read 11
                lum /= 7.0;
                // light  = lum * 1.9
                float light = lum * CrackLightGain;

                // twist  = sin(19 * h.x + 1.7 * sin(13 * h.y)) * cos(15.2 * h.y - 1.3 * sin(14.3 * h.x))
                float twist = CrackTwist(h);
                // phase  = 2.4 * pi * twist + 3 * atan2(key.y, key.x)
                // (A key straight along the view axis has no angle: 0, as the mock's atan2(0, 0); glint is 0 there anyway.)
                float keyAngle = any(key.xy != 0.0) ? atan2(key.y, key.x) : 0.0;
                float phase = CrackTwistTurns * PI * twist + CrackKeyTurn * keyAngle;
                // glint  = (0.5 + 0.5 * cos(phase))^2.2 * min(1, length(key.xy) * 2.2) * max(0, 1 + 1.0 * dot(glassTilt, key.xy)) * keyColour
                // (0.5 + 0.5 * cos is in 0..1; saturate only tells the compiler pow's base is never negative.)
                float3 glint = (pow(saturate(0.5 + 0.5 * cos(phase)), CrackGlintPower) * min(1.0, length(key.xy) * 2.2)
                    * max(0.0, 1.0 + CrackGlassGlint * dot(glassTilt, key.xy))) * keyColour;
                // line   = core * (0.08 + 0.55 * freed + 3.0 * glint) + halo * 0.22 * (0.35 + 1.4 * glint)
                // ("line" is an HLSL keyword.)
                float3 crackLine = core * (CrackLineBase + CrackWebBase * freed + CrackLineGlint * glint)
                    + halo * CrackHaloGain * (0.35 + 1.4 * glint);

                // f      = tilt * 1.6 + the glass's tilt
                float2 f = tilt * CrackFacetSlope + glassTilt;
                // facet  = (saturate((dot(f, key.xy) + key.z) / sqrt(dot(f, f) + 1))^14 - key.z^14) * 0.22 * freed * keyColour
                // (key.z is in 0..1 for a unit key toward the viewer; saturate only keeps pow's base off negatives.)
                float3 facet = ((pow(saturate((dot(f, key.xy) + key.z) / sqrt(dot(f, f) + 1.0)), CrackFacetPower)
                    - pow(saturate(key.z), CrackFacetPower)) * CrackFacetGain * freed) * keyColour;
                // haze   = 0.10 * length(tilt)
                float haze = CrackPlateHaze * length(tilt);
                // spark  = on * (1 - smoothstep(0.012, 0.11, age)) * tip * 2.2 * exp(-d / 0.0028)
                float spark = on * (1.0 - smoothstep(CrackTipFrom, CrackTipTo, age)) * tip * CrackTipGain * exp(-d / CrackTipLen);
                // reach  = length(h - impact), impact = (0.70 * aspect, 0.655)
                float reach = length(h - float2(CrackImpact.x * aspect, CrackImpact.y));
                // bruise = exp(-(reach / 0.030)^2) * smoothstep(2.0, 2.3, front) * inside
                float bruiseReach = reach / CrackBruiseReach;
                float bruise = exp(-bruiseReach * bruiseReach) * smoothstep(2.0, 2.3, front) * inside;
                // burst  = flash * (1.6 * on * exp(-d / 0.0040) + 0.40 * exp(-(reach / 0.30)^2) * inside)
                float burstReach = reach / CrackFlashReach;
                float burst = flash * (CrackFlashLine * on * exp(-d / CrackFlashLen)
                    + CrackFlashVeil * exp(-burstReach * burstReach) * inside);

                // colour = behind * (1 - 0.62 * core) * (1 - haze) * (1 - 0.45 * bruise)
                //        + (0.90, 0.95, 1.0) * (line + max(facet, -0.5 * haze) + spark + burst + 0.55 * bruise) * light
                float3 colour = behind * ((1.0 - CrackLineDark * core) * (1.0 - haze) * (1.0 - CrackBruiseDark * bruise))
                    + CrackWhite * ((crackLine + max(facet, -0.5 * haze) + spark + burst + CrackBruiseGain * bruise) * light);

                // out    = lerp(source(uv), colour, 1 - rim(uv))
                float rim = CrackRim(glass, uv);                                                         // read 12
                return float4(lerp(source.rgb, colour, 1.0 - rim), source.a);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
