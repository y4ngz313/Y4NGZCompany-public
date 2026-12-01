// #1789 W5-R: one direction of a separable Gaussian blur of a height map's red channel for the Y4NGZUI visor
// post-process (VisorRainStage runs it horizontally, then vertically). The host draws it with HDUtils.DrawFullScreen
// (DrawProcedural, 3 vertices, no mesh), so the vertex stage builds the triangle from SV_VertexID. One pass (index 0),
// no keywords: the variant set is exactly one program per graphics API.
// 9 taps at _VisorBlurStep (xy, UV) apart, weights exp(-i^2 / (2 sigma^2)) normalised to sum 1. With
// _VisorSourceBWeight > 0 each tap is max(_VisorSource, _VisorSourceB x weight), so one pass also combines two maps
// (the rain stage's drop heights and wet trails). The result is written to every channel.
// Properties are set through a MaterialPropertyBlock.
Shader "Hidden/Y4NGZ/Visor/Blur"
{
    Properties
    {
        [NoScaleOffset] _VisorSource ("Source (red)", 2D) = "black" {}
        [NoScaleOffset] _VisorSourceB ("Second source, max-combined (red)", 2D) = "black" {}
        _VisorSourceBWeight ("Second source weight (0 = not read)", Float) = 0
        _VisorBlurStep ("Tap step (xy, UV)", Vector) = (0, 0, 0, 0)
        _VisorBlurSigma ("Gaussian sigma (taps)", Float) = 1
    }

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" }

        Pass
        {
            Name "VisorBlur"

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

            // Taps on each side of the centre: 9 taps in all.
            #define VISOR_BLUR_RADIUS 4

            TEXTURE2D(_VisorSource);
            TEXTURE2D(_VisorSourceB);
            SAMPLER(sampler_LinearClamp);

            CBUFFER_START(UnityPerMaterial)
                float4 _VisorBlurStep;
                float _VisorSourceBWeight;
                float _VisorBlurSigma;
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
                output.uv = GetFullScreenTriangleTexCoord(vertexID);
                return output;
            }

            float Tap(float2 uv)
            {
                float value = SAMPLE_TEXTURE2D_LOD(_VisorSource, sampler_LinearClamp, uv, 0).r;
                if (_VisorSourceBWeight > 0.0)
                    value = max(value, SAMPLE_TEXTURE2D_LOD(_VisorSourceB, sampler_LinearClamp, uv, 0).r * _VisorSourceBWeight);
                return value;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float sigma = max(_VisorBlurSigma, 1e-3);
                float falloff = -0.5 / (sigma * sigma);
                float sum = 0.0;
                float total = 0.0;
                [unroll]
                for (int i = -VISOR_BLUR_RADIUS; i <= VISOR_BLUR_RADIUS; i++)
                {
                    float weight = exp(falloff * (float)(i * i));
                    sum += Tap(input.uv + _VisorBlurStep.xy * (float)i) * weight;
                    total += weight;
                }

                float value = sum / total;
                return float4(value, value, value, value);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
