// #1789 W5-R: levels on a height map's red channel for the Y4NGZUI visor post-process (VisorRainStage). The host
// draws it with HDUtils.DrawFullScreen (DrawProcedural, 3 vertices, no mesh), so the vertex stage builds the triangle
// from SV_VertexID. One pass (index 0), no keywords: the variant set is exactly one program per graphics API.
// _VisorLevels = (in-black, in-white, out-black, out-white), all 0..1: t = saturate((h - in-black) / (in-white -
// in-black)), and the result is lerp(out-black, out-white, t) for t > 0 and exactly 0 otherwise, so dry glass (and
// anything at or below in-black) stays 0 while a wet texel starts at out-black. The result is written to every channel.
// #1882 R6-R: _VisorLevelsEdge = (texel u, texel v, 0, 0) of the target writes 0 on its outermost texel ring
// (VisorRainLookModel.LevelsEdge), so a reader that samples outside 0..1 through a clamp sampler reads 0. (0, 0, 0, 0)
// is off, the default, and leaves every texel exactly as without it.
// Properties are set through a MaterialPropertyBlock.
Shader "Hidden/Y4NGZ/Visor/Levels"
{
    Properties
    {
        [NoScaleOffset] _VisorSource ("Source (red)", 2D) = "black" {}
        _VisorLevels ("Levels (in-black, in-white, out-black, out-white)", Vector) = (0, 1, 0, 1)
        _VisorLevelsEdge ("Zeroed edge ring (texel u, texel v, 0, 0); 0 is off", Vector) = (0, 0, 0, 0)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" }

        Pass
        {
            Name "VisorLevels"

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
                float4 _VisorLevels;
                float4 _VisorLevelsEdge;    // xy one texel of the target (1 / width, 1 / height), 0 = off; zw unused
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

            // VisorRainLookModel.LevelsEdge: the pixel centre lies on the outermost texel ring of the target. Only while
            // the edge is on (a texel above 0 on an axis); off, nothing matches.
            bool OnEdgeRing(float2 uv)
            {
                float2 texel = _VisorLevelsEdge.xy;
                return any(texel > 0.0)
                    && (uv.x < texel.x || uv.x > 1.0 - texel.x || uv.y < texel.y || uv.y > 1.0 - texel.y);
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float h = SAMPLE_TEXTURE2D_LOD(_VisorSource, sampler_LinearClamp, input.uv, 0).r;
                float range = max(_VisorLevels.y - _VisorLevels.x, 1e-5);
                float t = saturate((h - _VisorLevels.x) / range);
                float value = t > 0.0 ? lerp(_VisorLevels.z, _VisorLevels.w, t) : 0.0;
                if (OnEdgeRing(input.uv))
                    value = 0.0;
                return float4(value, value, value, value);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
