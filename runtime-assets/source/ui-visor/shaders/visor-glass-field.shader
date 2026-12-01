// The visor's glass field (visor-glass-field.hlsl reads it): one draw per frame by VisorRimMaskPass.RenderField through
// VisorGlassDraws.DrawField, from two blurred levels of the helmet rim mask (red, 1 on the helmet): the lip's level
// (_VisorFieldNarrow, the narrow level softened so the lip's taps sum it smoothly) and the coarse level
// (_VisorFieldCoarse). The draw is a fullscreen triangle (DrawProcedural,
// 3 vertices, no mesh), so the vertex stage builds the triangle from SV_VertexID. One pass (index 0, VisorGlassField), no
// keywords: the variant set is exactly one program per graphics API. Properties are set through a MaterialPropertyBlock;
// every radius, tap count and floor comes from VisorGlassDraws. Every Vector is a Vector, not a Color, so linear colour
// space passes it unchanged.
//
// Each level is gathered under the compact kernel w(o) = (1 - |o|^2 / R^2)^2 on a square grid of taps (frame heights,
// the aspect applied, so the kernel is round on screen); taps outside the disk take no read. The coverage C is the
// kernel-weighted mean of the mask, one half on a straight frame edge; the first moment M is the kernel-weighted mean of
// mask x o / R, pointing toward the frame.
//   r  lip      saturate(2 C) of the narrow level at the lip radius: 1 on the frame edge, 0 one lip radius inside
//   g  reach    saturate(2 C) of the coarse level at the reach radius: 1 at the frame, 0 one reach radius inside
//   ba toFrame  M / max(|M|, floor) of the two moments summed, packed * 0.5 + 0.5: unit near the frame, shortening
//               smoothly to 0 where two frames pull equally or none is in reach
// With no helmet in reach the output is (0, 0, 0.5, 0.5): flat glass.
Shader "Hidden/Y4NGZ/Visor/GlassField"
{
    Properties
    {
        [NoScaleOffset] _VisorFieldNarrow ("Rim mask, narrow level (red)", 2D) = "black" {}
        [NoScaleOffset] _VisorFieldCoarse ("Rim mask, coarse level (red)", 2D) = "black" {}
        _VisorFieldLip ("Lip kernel (radius fh, tap step fh, taps per side, unused)", Vector) = (0.05, 0.0125, 4, 0)
        _VisorFieldReach ("Reach kernel (radius fh, tap step fh, taps per side, unused)", Vector) = (0.3, 0.075, 4, 0)
        _VisorFieldFrame ("Frame (aspect, direction floor, unused, unused)", Vector) = (1, 0.02, 0, 0)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" }

        Pass
        {
            Name "VisorGlassField"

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

            TEXTURE2D(_VisorFieldNarrow);
            TEXTURE2D(_VisorFieldCoarse);
            SAMPLER(sampler_LinearClamp);

            CBUFFER_START(UnityPerMaterial)
                float4 _VisorFieldLip;   // x radius (frame heights), y tap step (frame heights), z taps to each side, w unused
                float4 _VisorFieldReach; // x radius (frame heights), y tap step (frame heights), z taps to each side, w unused
                float4 _VisorFieldFrame; // x aspect (width / height), y direction floor (a summed moment shorter than this shortens toFrame), zw unused
            CBUFFER_END

            static const int MaxTapsPerSide = 8; // the gather loops never run past (2 x 8 + 1)^2 taps, whatever the uniforms say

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

            // One level under the kernel round uv: x the coverage C (0..1), yz the first moment M (mask x o / R, frame heights).
            float3 Gather(TEXTURE2D_PARAM(level, levelSampler), float2 uv, float4 kernel, float aspect)
            {
                float radius = kernel.x;
                float spacing = kernel.y;
                int taps = min((int)kernel.z, MaxTapsPerSide);
                float invRadiusSqr = 1.0 / (radius * radius);
                float coverage = 0.0;
                float2 moment = float2(0.0, 0.0);
                float total = 0.0;
                [loop] for (int j = -taps; j <= taps; j++)
                {
                    [loop] for (int i = -taps; i <= taps; i++)
                    {
                        float2 o = float2(i, j) * spacing;
                        float w = saturate(1.0 - dot(o, o) * invRadiusSqr);
                        w *= w;
                        [branch] if (w > 0.0)
                        {
                            float mask = SAMPLE_TEXTURE2D_LOD(level, levelSampler, uv + float2(o.x / aspect, o.y), 0).r;
                            coverage += w * mask;
                            moment += o * (w * mask);
                            total += w;
                        }
                    }
                }

                // The centre tap always counts (w = 1), so total is at least 1.
                return float3(coverage, moment / radius) / total;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.uv;
                float aspect = _VisorFieldFrame.x;
                float3 lip = Gather(TEXTURE2D_ARGS(_VisorFieldNarrow, sampler_LinearClamp), uv, _VisorFieldLip, aspect);
                float3 reach = Gather(TEXTURE2D_ARGS(_VisorFieldCoarse, sampler_LinearClamp), uv, _VisorFieldReach, aspect);
                float2 moment = lip.yz + reach.yz;
                float2 toFrame = moment / max(length(moment), _VisorFieldFrame.y);
                return float4(saturate(2.0 * lip.x), saturate(2.0 * reach.x), toFrame * 0.5 + 0.5);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
