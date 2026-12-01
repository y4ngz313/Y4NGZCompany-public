// The visor glass of the Y4NGZUI visor post-process (VisorGlassStage): the first stage, so the marks on the glass
// composite over it unbent, and the only one that runs on a clean visor. The stage draws it with
// HDUtils.DrawFullScreen (DrawProcedural, 3 vertices, no mesh), so the vertex stage builds the triangle from
// SV_VertexID. One pass (index 0, VisorGlass), no keywords: the variant set is exactly one program per graphics API.
// Properties are set through a MaterialPropertyBlock
// (VisorGlassDraws.BindComposite); every strength, size and shape comes from VisorGlassDraws, and a part whose strength
// is 0 takes no read. The glass field, the edge reads and the key light are the globals of visor-glass-field.hlsl.
// Every Vector is a Vector, not a Color, so linear colour space passes it unchanged.
//
// The source, the rim mask (red, 1 on the helmet) and the glass field are read at the screen uv (u right, v up, (0, 0)
// bottom left); the rain height, the wear map, the sheen band and the streak's bow are in helmet space and ride the
// helmet's sway: they are read at HelmetUv(VisorRigHelmetUv(uv)), the maps through VisorGlassWarp. Sizes are frame
// heights. The glass field's lip is 1 on the frame (the brow and chin pieces) and falls to 0 one lip band in; its reach
// falls to 0 at the open centre; toFrame points toward the frame. Everything the glass does to the view stays inside the
// lip band (lip above 0): past it, in flat light, a pixel reads the source once, unshifted, and gains at most the sheen
// cap. Parts, in order:
// - Lip bend: inside the lip band the view is read from further in, by refraction x lip x curve (the chin's share of the
//   bend, 1 under the brow), so the glass magnifies toward the frame as a thick curved lens does and never folds; red
//   reads (1 + dispersion) and blue (1 - dispersion) of that shift and green their mean: a faint colour edge, never a
//   double image.
// - Absorption: a dark gradient and a cool tint over the lip (darkening x lip, lerp to the tint by lip).
// - Bevel: a thin bright line along the frame (the rim mask read the bevel width toward the frame), lit by the scene's
//   light well inside the glass (the mean of four wide taps round a point pulled in from the frame, past the dark
//   frame beside it) plus the glare's veil, eased under a ceiling and brighter where its normal (leaning away from the
//   frame) faces the key light's half vector: black where there is no light. A thin dark line runs just inside it (the
//   rim mask read the dark width further, minus the bright line).
// - Sheen: one broad soft band of reflected light in helmet space, placed by the key light's screen direction so it
//   slides as the view turns: the key colour times the view's luma.
// - Glare: the bright-pass chain (VisorGlassDraws.DrawBright; black in an ordinary scene) as a soft veil (veil level +
//   wide level) and a short streak of the streak level along a horizontal arc that bows with Glass Depth, in the bright
//   spot's own colour, stronger toward the frame (1 + gain x reach^2) and where the glass is wet (rain height), then
//   eased under a soft ceiling (light / (1 + luma / ceiling)) so the sun lights the glass without washing the screen.
// - Wear: the wear map (R smudges, G scratches, B dust, A grime gathered at the frame by lip and reach), lit only by the
//   glare's veil and, faintly, by the sheen: invisible in flat light.
// Outside the lip band the sheen and the wear it lights are held together to a few display levels over the pixel they
// light (CapScale), freed by lip inside it. The helmet keeps the frame: the change is scaled by (1 - rim mask). Every
// rim mask read is VisorRimMaskAt (visor-glass-field.hlsl): inside the lip band, near the helmet's edge, it averages
// the half-size mask along the edge, so its raster steps along a slanted edge do not show: the keep, the bevel and its
// dark line follow the edge's smooth line.
// Outside the lip band, off the sheen band and outside a glare, the output is the source texel exactly, alpha included.
// Reads per pixel: the source 1, the veil 2 while Glare is on, the glass field 4 (VisorGlassAt's B-spline): a clean
// pixel reads 7. Past the early-out add the rim mask 1; inside the lip band the rim mask 2 instead, the lip bend 2,
// the bevel 4 and the scene light 4, and each of the three rim mask reads near the edge 8 more; inside a glare the
// streak 6 and the rain height 1; and the wear 1. At most 51.
Shader "Hidden/Y4NGZ/Visor/Glass"
{
    Properties
    {
        [NoScaleOffset] _VisorSource ("Source", 2D) = "black" {}
        [NoScaleOffset] _VisorRimMask ("Helmet rim mask (red)", 2D) = "black" {}
        [NoScaleOffset] _VisorRainHeight ("Rain height, helmet space (red)", 2D) = "black" {}
        [NoScaleOffset] _VisorGlareStreak ("Glare chain, streak level", 2D) = "black" {}
        [NoScaleOffset] _VisorGlareVeil ("Glare chain, veil level", 2D) = "black" {}
        [NoScaleOffset] _VisorGlareWide ("Glare chain, wide level", 2D) = "black" {}
        [NoScaleOffset] _VisorGlassWear ("Wear map, helmet space (smudge, scratch, dust, grime)", 2D) = "black" {}
        _VisorSourceScale ("Source UV Scale (xy)", Vector) = (1, 1, 0, 0)
        _VisorSourceTexel ("Source Texel (1/w, 1/h, w, h)", Vector) = (1, 1, 1, 1)
        _VisorGlassHelmet ("Helmet (offset u, offset v, scale, aspect)", Vector) = (0, 0, 1, 1)
        _VisorGlassLip ("Lip (refraction, dispersion, darkening, bevel width)", Vector) = (0, 0, 0, 0.006)
        _VisorGlassBevel ("Bevel (gain, facing floor, facing power, normal tilt)", Vector) = (0, 0, 1, 0)
        _VisorGlassTint ("Tint (transmission at the frame rgb, unused)", Vector) = (1, 1, 1, 0)
        _VisorGlassScene ("Scene light (pull, tap spread, bevel light ceiling, unused)", Vector) = (0, 0.08, 1, 0)
        _VisorGlassSheen ("Sheen (gain, half width, slide, rest)", Vector) = (0, 0.12, 0, 0)
        _VisorGlassSheenAxis ("Sheen axis (unit normal xy, unused, unused)", Vector) = (0, 1, 0, 0)
        _VisorGlassCap ("Caps (sheen levels, unused, unused, unused)", Vector) = (0, 0, 0, 0)
        _VisorGlassBevelDark ("Bevel dark line (share, width, unused, unused)", Vector) = (0, 0, 0, 0)
        _VisorGlare ("Glare (veil gain, streak gain, wet gain, unused)", Vector) = (0, 0, 0, 0)
        _VisorGlareShape ("Glare Shape (ceiling, streak spacing, reach gain, streak bow)", Vector) = (1, 0.04, 0, 0)
        _VisorGlareMix ("Glare Mix (veil share, wide share, veil floor, wet height gain)", Vector) = (0, 0, 0, 0)
        _VisorGlareStreakWeights ("Streak weights (pair 1, pair 2, pair 3, unused)", Vector) = (0, 0, 0, 0)
        _VisorWear ("Wear (gain, mip, grime reach share, unused)", Vector) = (0, 0, 0, 0)
        _VisorWearWeights ("Wear weights (smudge, scratch, dust, grime)", Vector) = (0, 0, 0, 0)
        _VisorWearLight ("Wear light (veil gain, sheen gain, unused, unused)", Vector) = (0, 0, 0, 0)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" }

        Pass
        {
            Name "VisorGlass"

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
            TEXTURE2D(_VisorRainHeight);
            TEXTURE2D(_VisorGlareStreak);
            TEXTURE2D(_VisorGlareVeil);
            TEXTURE2D(_VisorGlareWide);
            TEXTURE2D(_VisorGlassWear);
            SAMPLER(sampler_LinearClamp);
            SAMPLER(sampler_TrilinearClamp);

            CBUFFER_START(UnityPerMaterial)
                float4 _VisorSourceScale;        // xy the source's UV scale
                float4 _VisorSourceTexel;        // xy 1 / frame size, zw frame size
                float4 _VisorGlassHelmet;        // x offset u, y offset v, z scale (all sanitised), w aspect (width / height)
                float4 _VisorGlassLip;           // x refraction at the frame (frame heights), y dispersion share, z darkening at the frame (0..1), w bevel width (frame heights)
                float4 _VisorGlassBevel;         // x gain, y facing floor (0..1), z facing power, w normal tilt (lean away from the frame per unit of z)
                float4 _VisorGlassTint;          // rgb transmission at the frame (1 = clear), w unused
                float4 _VisorGlassScene;         // x pull in from the frame at reach 1 (frame heights), y tap spread (frame heights), z the bevel's light ceiling (luma), w unused
                float4 _VisorGlassSheen;         // x gain, y half width (helmet frame heights), z slide (helmet frame heights per unit of key xy), w rest (helmet frame heights)
                float4 _VisorGlassSheenAxis;     // xy unit normal of the band (helmet frame heights), zw unused
                float4 _VisorGlassCap;           // x sheen cap (display levels / 255), yzw unused
                float4 _VisorGlassBevelDark;     // x dark line share (0..1), y dark line width past the bevel (frame heights), zw unused
                float4 _VisorGlare;              // x veil gain, y streak gain, z wet gain, w unused
                float4 _VisorGlareShape;         // x ceiling (luma), y streak spacing (frame heights), z reach glare gain, w streak bow
                float4 _VisorGlareMix;           // x veil level share, y wide level share, z veil floor (largest channel), w wet height gain
                float4 _VisorGlareStreakWeights; // xyz the streak's tap pairs 1, 2 and 3 out, w unused
                float4 _VisorWear;               // x gain (0 = off), y mip, z grime reach share, w unused
                float4 _VisorWearWeights;        // rgba the weights of smudge, scratch, dust and grime
                float4 _VisorWearLight;          // x veil gain, y sheen gain, zw unused
            CBUFFER_END

            static const float3 LumaWeights = float3(0.2126, 0.7152, 0.0722); // Rec. 709 luma of linear rgb
            static const float SrgbLinearSlope = 12.92;                       // the sRGB curve's linear toe
            static const float SrgbPowerScale = 2.4 / 1.055;                  // d(linear) / d(sRGB) of the power segment, times linear^(1 - 1/2.4)
            static const float SrgbPowerExponent = 1.0 - 1.0 / 2.4;
            static const float AddedFloor = 1e-6;                             // keeps a cap's division finite for a black light

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(uint vertexID : SV_VertexID)
            {
                Varyings output;
                output.positionCS = GetFullScreenTriangleVertexPosition(vertexID);
                // HDRP's fullscreen-triangle uv is already viewport space (v up) on every API.
                output.uv = GetFullScreenTriangleTexCoord(vertexID);
                return output;
            }

            // VisorHelmetSpaceModel.HelmetCoordinate on both axes: (screen - 0.5 - offset) / scale + 0.5.
            float2 HelmetUv(float2 uv)
            {
                return (uv - 0.5 - _VisorGlassHelmet.xy) / _VisorGlassHelmet.z + 0.5;
            }

            float4 Source(float2 uv)
            {
                return SAMPLE_TEXTURE2D_LOD(_VisorSource, sampler_LinearClamp, uv * _VisorSourceScale.xy, 0);
            }

            // The source off this pixel, kept to the frame's texel centres.
            float3 SourceNear(float2 uv)
            {
                float2 low = 0.5 * _VisorSourceTexel.xy;
                return Source(clamp(uv, low, 1.0 - low)).rgb;
            }

            // The rim mask at a screen uv for a pixel with glass g: 1 on the helmet, smooth along its edge inside the lip band.
            float Mask(VisorGlass g, float2 uv)
            {
                return VisorRimMaskAt(TEXTURE2D_ARGS(_VisorRimMask, sampler_LinearClamp), g, uv);
            }

            // One tap pair of the streak (two reads of the streak level): reach frame widths to each side, rise up.
            float3 StreakPair(float2 uv, float reach, float rise)
            {
                return SAMPLE_TEXTURE2D_LOD(_VisorGlareStreak, sampler_LinearClamp, uv + float2(reach, rise), 0).rgb
                    + SAMPLE_TEXTURE2D_LOD(_VisorGlareStreak, sampler_LinearClamp, uv + float2(-reach, rise), 0).rgb;
            }

            // The scene's light round a screen uv (4 reads): the mean colour of four diagonal taps the tap spread away.
            float3 SceneLight(float2 uv, float aspect)
            {
                float2 o = _VisorGlassScene.y * float2(1.0 / aspect, 1.0);
                return 0.25 * (SourceNear(uv + o) + SourceNear(uv - o) + SourceNear(uv + float2(o.x, -o.y)) + SourceNear(uv + float2(-o.x, o.y)));
            }

            // The sheen band at a helmet uv, 0..1: (1 - (d / half width)^2)^2 for the distance d (helmet frame heights)
            // from the band's centre line, which lies across the band's axis at rest + slide x dot(key xy, axis). 0
            // while the sheen gain is 0.
            float SheenBand(float2 hUv, float aspect)
            {
                float2 p = (hUv - 0.5) * float2(aspect, 1.0);
                float2 axis = _VisorGlassSheenAxis.xy;
                float centre = _VisorGlassSheen.w + _VisorGlassSheen.z * dot(VisorKeyDirection().xy, axis);
                float d = (dot(p, axis) - centre) / _VisorGlassSheen.y;
                float band = saturate(1.0 - d * d);
                return _VisorGlassSheen.x > 0.0 ? band * band : 0.0;
            }

            // The share of an added light of luma added that keeps it within levels (display levels / 255) of the
            // sRGB-encoded pixel of luma transmitted it lands on: the linear step of that many sRGB levels at
            // transmitted, over added; 1 when the light fits.
            float CapScale(float transmitted, float added, float levels)
            {
                float levelStep = levels * max(1.0 / SrgbLinearSlope, SrgbPowerScale * pow(max(transmitted, 0.0), SrgbPowerExponent));
                return min(1.0, levelStep / max(added, AddedFloor));
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.uv;
                float4 source = Source(uv);                                                   // read 1
                float aspect = _VisorGlassHelmet.w;

                // 1. The glare's veil here, while Glare is on (reads 2, 3); an ordinary scene leaves the chain black.
                float3 veil = float3(0.0, 0.0, 0.0);
                [branch] if (_VisorGlare.x > 0.0)
                {
                    veil = _VisorGlareMix.x * SAMPLE_TEXTURE2D_LOD(_VisorGlareVeil, sampler_LinearClamp, uv, 0).rgb
                        + _VisorGlareMix.y * SAMPLE_TEXTURE2D_LOD(_VisorGlareWide, sampler_LinearClamp, uv, 0).rgb;
                }
                bool glare = max(veil.r, max(veil.g, veil.b)) > _VisorGlareMix.z;

                // 2. The glass here (reads 4 to 7) and the sheen band (no read).
                VisorGlass g = VisorGlassAt(uv);
                float2 hUv = HelmetUv(VisorRigHelmetUv(uv));
                float band = SheenBand(hUv, aspect);

                // 3. Outside the lip band, off the sheen and outside a glare: the source texel exactly.
                [branch] if (!glare && !(g.lip > 0.0) && !(band > 0.0))
                    return source;

                // 4. The helmet keeps the frame (read 8; inside the lip band 2, or 10 near the edge).
                float2 toFrameUv = float2(g.toFrame.x / aspect, g.toFrame.y);
                float keep = 1.0 - Mask(g, uv);
                [branch] if (keep <= 0.0)
                    return source;

                float3 colour = source.rgb;

                // 5. Lip bend (2 reads): read from further in, red a little further and blue a little nearer than green.
                [branch] if (g.lip > 0.0 && _VisorGlassLip.x > 0.0)
                {
                    float2 shiftUv = toFrameUv * (_VisorGlassLip.x * g.lip * g.curve);
                    float3 red = SourceNear(uv - shiftUv * (1.0 + _VisorGlassLip.y));
                    float3 blue = SourceNear(uv - shiftUv * (1.0 - _VisorGlassLip.y));
                    colour = float3(red.r, 0.5 * (red.g + blue.g), blue.b);
                }

                // 6. Absorption over the lip: its dark gradient and its cool tint.
                colour *= (1.0 - _VisorGlassLip.z * g.lip) * lerp(float3(1.0, 1.0, 1.0), _VisorGlassTint.rgb, g.lip);
                float transmitted = dot(colour, LumaWeights);
                float3 light = float3(0.0, 0.0, 0.0);

                // 7. Bevel (two rim mask reads: 4 reads, or up to 20 near the edge): the rim mask the bevel width toward the
                // frame is 1 within that width of it, and the rim mask the dark width further, minus that, is 1 on the dark
                // line just inside it. The bright line takes the scene's light well inside the glass (4 reads) and the
                // glare's veil, eased under the ceiling: black with no light.
                [branch] if (g.lip > 0.0 && (_VisorGlassBevel.x > 0.0 || _VisorGlassBevelDark.x > 0.0))
                {
                    float edge = Mask(g, uv + toFrameUv * _VisorGlassLip.w);
                    float inner = saturate(Mask(g, uv + toFrameUv * (_VisorGlassLip.w + _VisorGlassBevelDark.y)) - edge);
                    colour *= 1.0 - _VisorGlassBevelDark.x * inner;
                    [branch] if (edge > 0.0 && _VisorGlassBevel.x > 0.0)
                    {
                        float3 lit = SceneLight(uv - toFrameUv * (_VisorGlassScene.x * g.reach), aspect) + veil;
                        float3 normal = normalize(float3(-g.toFrame * _VisorGlassBevel.w, 1.0));
                        float3 halfVector = normalize(VisorKeyDirection() + float3(0.0, 0.0, 1.0));
                        float facing = lerp(_VisorGlassBevel.y, 1.0, pow(saturate(dot(normal, halfVector)), _VisorGlassBevel.z));
                        light += lit * (edge * facing * _VisorGlassBevel.x / (1.0 + dot(lit, LumaWeights) / _VisorGlassScene.z));
                    }
                }

                // 8. Sheen: the key colour times the view's luma over the band, held to the sheen cap below.
                float3 sheen = VisorKeyColour() * (transmitted * band * _VisorGlassSheen.x);

                // 9. Glare: light from a very bright spot scattered on the glass.
                float ease = 0.0;
                [branch] if (glare)
                {
                    // The streak (6 reads): taps along a horizontal arc, its ends dropping above the centre and rising
                    // below it, flat at Glass Depth 0.
                    float reachHeights = _VisorGlareShape.y * _VisorGlassHelmet.z;
                    float reach = reachHeights / aspect;
                    float rise = _VisorGlareShape.w * (hUv.y - 0.5) * 2.0 * reachHeights * reachHeights;
                    float3 streak = _VisorGlareStreakWeights.x * StreakPair(uv, reach, rise)
                        + _VisorGlareStreakWeights.y * StreakPair(uv, 2.0 * reach, 4.0 * rise)
                        + _VisorGlareStreakWeights.z * StreakPair(uv, 3.0 * reach, 9.0 * rise);
                    float3 glareLight = veil * _VisorGlare.x + streak * _VisorGlare.y;

                    // Toward the frame the curved glass scatters more.
                    glareLight *= 1.0 + _VisorGlareShape.z * g.reach * g.reach;

                    // Wet glass scatters more (1 read, while the glass is wet).
                    [branch] if (_VisorGlare.z > 0.0)
                    {
                        float wet = SAMPLE_TEXTURE2D_LOD(_VisorRainHeight, sampler_LinearClamp, VisorGlassWarp(g, hUv), 0).r;
                        glareLight *= 1.0 + _VisorGlare.z * saturate(wet * _VisorGlareMix.w);
                    }

                    // The soft ceiling: a dim glare passes nearly whole, the sun's levels off near the ceiling.
                    ease = 1.0 / (1.0 + dot(glareLight, LumaWeights) / _VisorGlareShape.x);
                    light += glareLight * ease;
                }

                // 10. Wear (1 read, the wear map): lit only by the glare's veil and, faintly, by the sheen.
                float3 sheenWear = float3(0.0, 0.0, 0.0);
                [branch] if (_VisorWear.x > 0.0)
                {
                    float3 sheenLight = sheen * _VisorWearLight.y;
                    float3 glareLight = veil * (_VisorWearLight.x * ease);
                    float3 wearLight = sheenLight + glareLight;
                    [branch] if (max(wearLight.r, max(wearLight.g, wearLight.b)) > 0.0)
                    {
                        float4 wear = SAMPLE_TEXTURE2D_LOD(_VisorGlassWear, sampler_TrilinearClamp, VisorGlassWarp(g, hUv), _VisorWear.y);
                        wear.a *= max(g.lip, g.reach * _VisorWear.z);
                        float amount = dot(wear, _VisorWearWeights) * _VisorWear.x;
                        sheenWear = sheenLight * amount;
                        light += glareLight * amount;
                    }
                }

                // 11. The sheen and the wear it lights, held together to the sheen cap outside the lip band and freed by
                // lip inside it.
                float3 steady = sheen + sheenWear;
                light += steady * lerp(CapScale(transmitted, dot(steady, LumaWeights), _VisorGlassCap.x), 1.0, g.lip);

                // 12. Off the helmet only; alpha is the source's.
                return float4(source.rgb + (colour + light - source.rgb) * keep, source.a);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
