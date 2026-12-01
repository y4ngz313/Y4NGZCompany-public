// #1789 W5-A: fullscreen-triangle blit for the Y4NGZUI visor post-process stages. The host draws it with
// HDUtils.DrawFullScreen (DrawProcedural, 3 vertices, no mesh), so the vertex stage builds the triangle from
// SV_VertexID. One pass (index 0), no keywords: the variant set is exactly one program per graphics API.
// Mode 0 copies the source (rgba unchanged), mode 1 multiplies rgb by the tint (a = 1), mode 2 views the red
// channel of an R8/R16 mask as grey times the tint (a = 1), mode 3 views the alpha channel the same way (a = 1).
// Properties are set through a MaterialPropertyBlock.
// _VisorTint is a Vector, not a Color, so the value reaches the shader unchanged in linear colour space.
Shader "Hidden/Y4NGZ/Visor/Blit"
{
    Properties
    {
        [NoScaleOffset] _VisorSource ("Source", 2D) = "black" {}
        _VisorSourceScale ("Source UV Scale (xy)", Vector) = (1, 1, 0, 0)
        _VisorTint ("Tint (rgb; a unused)", Vector) = (1, 1, 1, 1)
        _VisorMode ("Mode (0 copy, 1 tinted copy, 2 red channel, 3 alpha channel)", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" }

        Pass
        {
            Name "VisorBlit"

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
                float4 _VisorSourceScale;
                float4 _VisorTint;
                float _VisorMode;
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

            float4 Frag(Varyings input) : SV_Target
            {
                float4 source = SAMPLE_TEXTURE2D_LOD(_VisorSource, sampler_LinearClamp, input.uv * _VisorSourceScale.xy, 0);
                if (_VisorMode < 0.5)
                    return source;
                if (_VisorMode < 1.5)
                    return float4(source.rgb * _VisorTint.rgb, 1.0);
                if (_VisorMode < 2.5)
                    return float4(source.rrr * _VisorTint.rgb, 1.0);
                return float4(source.aaa * _VisorTint.rgb, 1.0);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
