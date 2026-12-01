// #1789 W5-B, #1882 R6-B: the visor blood composite for the Y4NGZUI visor post-process Blood stage (VisorBloodStage). The
// stage draws it with HDUtils.DrawFullScreen (DrawProcedural, 3 vertices, no mesh) from the stage source into the stage
// destination, filling all of it, so the vertex stage builds the triangle from SV_VertexID. One pass (index 0), no
// keywords: the variant set is exactly one program per graphics API. Properties are set through a
// MaterialPropertyBlock; every tuning value comes from VisorBloodModel through them, none is written here (only the
// shape of the rule is: the 0.001 presence threshold, the +-1.5 texel slope taps, the 0.45..1 deep-body band, and the
// x2 slope, x3 thickness and x4 half-and-half factors). VisorBloodModel holds the CPU twin of this pass on flat glass.
//
// The source is the pre-tonemap linear HDR frame (B10G11R11). Blood is a liquid on the glass, not a tint: the scene
// behind it is absorbed per channel by thickness (Beer-Lambert; human red and the creature's colour mixed by the
// canvas share, and darker where the two share a pixel, so they never make a third colour), it gives back its own body
// colour lit by a floor plus the scene's luminance (thick blood less of it: dark crimson), it goes denser and browner as
// it dries, its contact line reads darker, and while wet it bends the view by its thickness slope and catches a tight
// highlight scaled by the scene's luminance. Wet and dry follow the age less a time per unit thickness: thin parts first.
//
// Canvas (R thickness, G age s, B live bead, A creature share) is in helmet space and read through the visor's glass
// field (visor-glass-field.hlsl): at each pixel's place on the helmet at rest (VisorRigHelmetUv, so the blood rides the
// helmet's sway; then HelmetUv: the stage's helmet offset and scale) moved by VisorGlassWarp, so blood foreshortens
// toward the frame of the curved glass; outside 0..1 it reads as no blood. The rim mask (red, 1 on the helmet), the
// glass field and the source are read at the screen uv, which is viewport space on every API (u right, v up, (0, 0)
// bottom left: GetFullScreenTriangleTexCoord handles the flip); the slope, the bend and the key light are in that space.
// Toward the frame the glass bends the view more (VisorGlassBend) and tilts the highlight's normal toward the frame
// (VisorGlassNormal's lean mirrored, as the rain's); the key light is the visor's shared one (VisorKeyDirection), its
// colour tints the highlight (VisorKeyColour). On flat glass with the helmet at rest (a black field, _Y4HelmetRig 0) the
// glass changes nothing. The helmet rim keeps the frame: the bend and the blood are scaled by (1 - rim), so under a full
// rim, or with no blood, the output is the frame's own texel.
// Reads per pixel, 7 plus the glass field's: canvas 5 (the centre and four at +-1.5 texels for the slope, all through
// the warp), rim 1 (VisorRimMaskAt: inside the lip band 2, or 2 more than its edge reads at the edge itself, so the
// half-size mask's raster steps do not show where blood meets the helmet), source 1 (bent).
Shader "Hidden/Y4NGZ/Visor/BloodComposite"
{
    Properties
    {
        [NoScaleOffset] _VisorSource ("Source", 2D) = "black" {}
        [NoScaleOffset] _BloodCanvas ("Canvas (R thickness, G age s, B live bead, A creature share)", 2D) = "black" {}
        [NoScaleOffset] _VisorRimMask ("Helmet rim mask (red)", 2D) = "black" {}
        _VisorSourceScale ("Source UV Scale (xy)", Vector) = (1, 1, 0, 0)
        _BloodTexel ("Canvas texel (x 1 / w, y 1 / h, z w, w h)", Vector) = (0, 0, 0, 0)
        _BloodHelmet ("Helmet (x offset u, y offset v, z scale, w slope gain)", Vector) = (0, 0, 1, 1)
        _BloodWet ("Wet (x hold s, y span s, z per thickness s)", Vector) = (0, 0, 0, 0)
        _BloodDry ("Dry (x start s, y span s, z per thickness s, w highlight floor)", Vector) = (0, 0, 0, 0)
        _BloodSigma ("Human absorption (rgb)", Vector) = (0, 0, 0, 0)
        _BloodBody ("Human body colour (rgb linear)", Vector) = (0, 0, 0, 0)
        _BloodCreatureSigma ("Creature absorption (rgb)", Vector) = (0, 0, 0, 0)
        _BloodCreatureBody ("Creature body colour (rgb linear)", Vector) = (0, 0, 0, 0)
        _BloodOptics ("Optics (x density, y dry denser, z edge dark, w overlap dark)", Vector) = (0, 0, 0, 0)
        _BloodBodyLook ("Body (x k, y ambient floor, z ambient scene, w deep)", Vector) = (0, 0, 0, 0)
        _BloodDryBody ("Dry body multiplier (rgb)", Vector) = (0, 0, 0, 0)
        _BloodLook ("Look (x distortion, y normal gain, z highlight gain, w highlight power)", Vector) = (0, 0, 0, 0)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" }

        Pass
        {
            Name "VisorBloodComposite"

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
            TEXTURE2D(_BloodCanvas);
            TEXTURE2D(_VisorRimMask);
            SAMPLER(sampler_LinearClamp);

            CBUFFER_START(UnityPerMaterial)
                float4 _VisorSourceScale;
                float4 _BloodTexel;
                float4 _BloodHelmet;
                float4 _BloodWet;
                float4 _BloodDry;
                float4 _BloodSigma;
                float4 _BloodBody;
                float4 _BloodCreatureSigma;
                float4 _BloodCreatureBody;
                float4 _BloodOptics;
                float4 _BloodBodyLook;
                float4 _BloodDryBody;
                float4 _BloodLook;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(uint vertexID : SV_VertexID)
            {
                Varyings output;
                output.positionCS = GetFullScreenTriangleVertexPosition(vertexID);
                // HDRP's fullscreen-triangle uv is already viewport space (v up) on every API: GetFullScreenTriangleTexCoord
                // handles the platform flip, so uv is used as it is everywhere.
                output.uv = GetFullScreenTriangleTexCoord(vertexID);
                return output;
            }

            // VisorHelmetSpaceModel.HelmetCoordinate on both axes: (screen - 0.5 - offset) / scale + 0.5.
            float2 HelmetUv(float2 uv)
            {
                return (uv - 0.5 - _BloodHelmet.xy) / _BloodHelmet.z + 0.5;
            }

            // The canvas at a helmet uv (one read). Outside 0..1 the helmet has moved this part of the view off the
            // canvas, and it reads as no blood: a clamped read would smear the edge row.
            float4 Canvas(float2 helmetUv)
            {
                float inside = all(helmetUv >= 0.0) && all(helmetUv <= 1.0) ? 1.0 : 0.0;
                return SAMPLE_TEXTURE2D_LOD(_BloodCanvas, sampler_LinearClamp, helmetUv, 0) * inside;
            }

            // The thickness that shows at a helmet uv: the kept blood or a live bead (one read).
            float Thickness(float2 helmetUv)
            {
                float4 c = Canvas(helmetUv);
                return max(c.r, c.b);
            }

            float Luma(float3 rgb)
            {
                return dot(rgb, float3(0.2126, 0.7152, 0.0722));
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.uv;

                // 1. The helmet rim keeps the frame.
                VisorGlass glass = VisorGlassAt(uv);
                float keep = 1.0 - VisorRimMaskAt(TEXTURE2D_ARGS(_VisorRimMask, sampler_LinearClamp), glass, uv);

                // 2. The blood on the glass in front of this pixel, read through the glass warp.
                float2 helmetUv = HelmetUv(VisorRigHelmetUv(uv));
                float2 canvasUv = VisorGlassWarp(glass, helmetUv);
                float4 c = Canvas(canvasUv);
                float th = max(c.r, c.b);
                float live = c.b > 0.001 ? 1.0 : 0.0;

                // 3. Wet while fresh and dry later, each by the age less a time per unit thickness; a live bead is wet.
                float wet = max((1.0 - smoothstep(_BloodWet.x, _BloodWet.x + max(_BloodWet.y, 1e-4), c.g - _BloodWet.z * c.r))
                    * (c.r > 0.001 ? 1.0 : 0.0), live);
                float dry = smoothstep(_BloodDry.x, _BloodDry.x + max(_BloodDry.y, 1e-4), c.g - _BloodDry.z * c.r) * (1.0 - live);

                // 4. The thickness slope over +-1.5 texels about the canvas read (x right, y up), times the slope gain so
                //    the bend, the highlight and the darker contact line look the same at any resolution.
                float2 reach = _BloodTexel.xy * 1.5;
                float2 slope = float2(
                    Thickness(canvasUv + float2(reach.x, 0.0)) - Thickness(canvasUv - float2(reach.x, 0.0)),
                    Thickness(canvasUv + float2(0.0, reach.y)) - Thickness(canvasUv - float2(0.0, reach.y))) * _BloodHelmet.w;

                // 5. Wet blood bends the view by its slope, off the rim only, and more toward the frame: the one source
                //    read. The bend is in frame heights; u takes it times height / width.
                float distortion = _BloodLook.x;
                float2 bend = clamp(slope * (distortion * wet * keep), -distortion, distortion) * VisorGlassBend(glass);
                float2 sourceUv = uv + float2(bend.x * _BloodTexel.w * _BloodTexel.x, bend.y);
                float3 source = SAMPLE_TEXTURE2D_LOD(_VisorSource, sampler_LinearClamp, sourceUv * _VisorSourceScale.xy, 0).rgb;
                float sourceLuma = Luma(source);

                // 6. The scene through the blood and the blood's own colour. Where human and creature blood share a pixel
                //    half and half, the overlap absorbs most.
                float share = saturate(c.a);
                float3 sigma = lerp(_BloodSigma.rgb, _BloodCreatureSigma.rgb, share) + _BloodOptics.w * 4.0 * share * (1.0 - share);
                float3 body = lerp(_BloodBody.rgb, _BloodCreatureBody.rgb, share)
                    * lerp(float3(1.0, 1.0, 1.0), _BloodDryBody.rgb, dry);
                float depth = th * _BloodOptics.x * (1.0 + _BloodOptics.y * dry)
                    * (1.0 + _BloodOptics.z * saturate(length(slope) * 2.0));
                float3 through = exp(-depth * sigma);
                float ambient = _BloodBodyLook.y + _BloodBodyLook.z * sourceLuma;
                float shown = (1.0 - exp(-th * _BloodBodyLook.x)) * (1.0 - _BloodBodyLook.w * smoothstep(0.45, 1.0, th));
                float3 colour = source * through + body * (ambient * shown);

                // 7. The wet highlight from the slope's normal, tilted toward the frame by the glass, under the key light,
                //    scaled by the scene's own luminance and tinted by the key's colour.
                float2 tilt = -slope * _BloodLook.y - VisorGlassNormal(glass).xy;
                float3 halfVector = normalize(VisorKeyDirection() + float3(0.0, 0.0, 1.0));
                float facing = saturate(dot(float3(tilt, 1.0), halfVector) * rsqrt(dot(tilt, tilt) + 1.0));
                colour += pow(facing, max(_BloodLook.w, 1.0)) * _BloodLook.z * wet * saturate(th * 3.0) * (_BloodDry.w + sourceLuma)
                    * VisorKeyColour();

                // 8. Off the rim only; opaque: the stage fills all of the destination.
                return float4(source + (colour - source) * keep, 1.0);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
