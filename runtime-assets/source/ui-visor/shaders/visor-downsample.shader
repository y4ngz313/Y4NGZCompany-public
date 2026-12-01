// #1789 W5-F: one level of the visor fog's blur pyramid. VisorFogStage draws it with HDUtils.DrawFullScreen
// (DrawProcedural, 3 vertices, no mesh), so the vertex stage builds the triangle from SV_VertexID. One pass (index 0),
// no keywords: the variant set is exactly one program per graphics API.
// A 9-tap tent (weights 1 2 1 / 2 4 2 / 1 2 1 over 16) at offsets of _VisorSourceTexel.xy * _VisorSpread around the
// destination pixel; each bilinear tap already averages 2 x 2 source texels, so a half-size destination at spread 1
// reads a smooth 4 x 4 footprint. The source is a fixed-size Texture2D (UV scale 1, 1). _VisorSourceTexel is passed
// explicitly (xy = 1 / source size) rather than through the _TexelSize auto-binding.
// _VisorThreshold >= 0 turns on a soft bright-pass on the filtered colour, rgb * max(0, luma - t) / max(luma, 1e-4)
// (Rec. 709 luma, alpha kept); below 0 the pass is a plain blur. Properties are set through a MaterialPropertyBlock.
Shader "Hidden/Y4NGZ/Visor/Downsample"
{
    Properties
    {
        [NoScaleOffset] _VisorSource ("Source", 2D) = "black" {}
        _VisorSourceTexel ("Source texel (xy = 1 / size, zw = size)", Vector) = (1, 1, 1, 1)
        _VisorSpread ("Tap spread in source texels", Float) = 1
        _VisorThreshold ("Bright-pass threshold (below 0 = plain blur)", Float) = -1
    }

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" }

        Pass
        {
            Name "VisorDownsample"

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

            TEXTURE2D(_VisorSource);
            SAMPLER(sampler_LinearClamp);

            CBUFFER_START(UnityPerMaterial)
                float4 _VisorSourceTexel;
                float _VisorSpread;
                float _VisorThreshold;
            CBUFFER_END

            static const float3 LumaWeights = float3(0.2126, 0.7152, 0.0722); // Rec. 709 luma of linear rgb
            static const float LumaFloor = 1e-4; // keeps the bright-pass division finite on black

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

            float4 Tap(float2 uv)
            {
                return SAMPLE_TEXTURE2D_LOD(_VisorSource, sampler_LinearClamp, uv, 0);
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.uv;
                float2 d = _VisorSourceTexel.xy * _VisorSpread;
                float4 c = Tap(uv) * 4.0;
                c += (Tap(uv + float2(d.x, 0.0)) + Tap(uv - float2(d.x, 0.0))
                    + Tap(uv + float2(0.0, d.y)) + Tap(uv - float2(0.0, d.y))) * 2.0;
                c += Tap(uv + d) + Tap(uv - d) + Tap(uv + float2(d.x, -d.y)) + Tap(uv + float2(-d.x, d.y));
                c *= 1.0 / 16.0;
                if (_VisorThreshold >= 0.0)
                {
                    float luma = dot(c.rgb, LumaWeights);
                    c.rgb *= max(0.0, luma - _VisorThreshold) / max(luma, LumaFloor);
                }
                return c;
            }
            ENDHLSL
        }
    }

    Fallback Off
}
