// #1789 W5-R, #1882 R6-R: the rain height field of the Y4NGZUI visor post-process (VisorRainStage). Three passes, no
// keywords: the variant set is exactly one program per pass per graphics API. Every pass writes the height in red.
// Pass 0 VisorRainDrops draws one dome per drop of _VisorRainDrops and pass 1 VisorRainTrail one capsule per runner
// trail stamp of _VisorRainTrails, both with CommandBuffer.DrawProcedural (6 vertices per instance, no mesh,
// instance = vertexID / 6, corner = vertexID % 6) and max-blended (BlendOp Max) into an R16 height map. Pass 2
// VisorRainDecay is a fullscreen triangle (HDUtils.DrawFullScreen, 3 vertices) that multiplies the trail map by
// _VisorTrailKeep (Blend DstColor Zero).
// A drop's dome is VisorRainLookModel.DropHeightTrigFree: its outline wobbles with two slow lobes set by the drop's own
// seed, is fuller toward the way it points by its sag, and is drawn out behind by its stretch while it runs or pools on
// the chin edge.
// Sim positions are helmet UV (0..1, bottom to top), so the map is in helmet space: the texel at (u, v) holds the water
// at helmet UV (u, v). Radii and lengths are in frame-height units, so a horizontal length becomes UV by
// / _VisorAspect. VisorSimToClip is the one place that maps sim UV to clip space.
// Properties (the two structured buffers included) are set through a MaterialPropertyBlock.
Shader "Hidden/Y4NGZ/Visor/RainHeight"
{
    Properties
    {
        _VisorAspect ("Frame aspect (width / height)", Float) = 1
        _VisorTrailKeep ("Trail keep factor (decay pass)", Float) = 1
    }

    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"

    // Mirrors VisorRainGpuDrop (VisorRainSimModel.cs), 32 bytes.
    struct VisorRainGpuDrop
    {
        float2 pos;     // centre, sim UV (y up)
        float radius;   // frame-height units
        float height;   // dome peak 0..1
        float angle;    // radians, atan2(y, x) of the way the drop points (y up); at rest straight down, a chin pool along the edge
        float stretch;  // how far a run or a chin pool is drawn out behind its centre, >= 1 (exactly 1 otherwise)
        float seed;     // the drop's own seed (0..100): the phase of its outline's lobes
        float sag;      // how much fuller the half it points toward is (0 for a run)
    };

    // Mirrors VisorRainGpuTrail (VisorRainSimModel.cs), 32 bytes: one capsule from a to b.
    struct VisorRainGpuTrail
    {
        float2 a;       // runner centre before the step, sim UV
        float2 b;       // runner centre after the step, sim UV
        float radius;   // half width of the wet streak, frame-height units
        float height;   // stamp height 0..1
        float2 pad;
    };

    StructuredBuffer<VisorRainGpuDrop> _VisorRainDrops;
    StructuredBuffer<VisorRainGpuTrail> _VisorRainTrails;

    CBUFFER_START(UnityPerMaterial)
        float _VisorAspect;
        float _VisorTrailKeep;
    CBUFFER_END

    // The quad reaches this far past the dome's widest outline or the capsule's edge (in radii), so rasterisation never
    // clips its rim.
    static const float VisorQuadMargin = 1.08;

    // A drop's outline (VisorRainLookModel): r(a) = radius (1 + LobeA cos(2a + seed) + LobeB cos(3a + LobeBSeedFactor
    // seed) + sag cos(a)). The angle factors 2 and 3 (LobeAFrequency, LobeBFrequency) are the double- and triple-angle
    // identities in FragDrop.
    static const float VisorLobeA = 0.10;           // LobeA
    static const float VisorLobeB = 0.06;           // LobeB
    static const float VisorLobeBSeedFactor = 1.7;  // LobeBSeedFactor

    // The two triangles of one instance's quad, corners in -1..1 (Cull Off, so the winding does not matter).
    static const float2 VisorQuadCorners[6] =
    {
        float2(-1.0, -1.0), float2(1.0, -1.0), float2(1.0, 1.0),
        float2(-1.0, -1.0), float2(1.0, 1.0), float2(-1.0, 1.0)
    };

    // Sim UV (y up) to clip space. The later passes read this map with GetFullScreenTriangleTexCoord, which on every
    // renderer this shader builds for (UNITY_UV_STARTS_AT_TOP) puts texcoord v = 0 at clip y = +1; writing sim Y at
    // clip y = 1 - 2Y makes the texel those passes read at texcoord (x, y) hold sim (x, y). HDRP renders its camera
    // buffers with the y-flipped GPU projection, so a stage source's texcoord v = 1 is the top of the image, and a
    // drop near sim Y = 1 lands at the top of the final image. The Pilot verifies that vertical orientation; if it
    // comes out upside down, the flip is the one line that sets pos01 below.
    float4 VisorSimToClip(float2 simUv)
    {
    #if UNITY_UV_STARTS_AT_TOP
        float2 pos01 = float2(simUv.x, 1.0 - simUv.y);
    #else
        float2 pos01 = simUv;
    #endif
        return float4(pos01 * 2.0 - 1.0, UNITY_NEAR_CLIP_VALUE, 1.0);
    }

    // A frame-height-unit offset to sim UV.
    float2 VisorHeightUnitsToUv(float2 offset)
    {
        return float2(offset.x / max(_VisorAspect, 1e-4), offset.y);
    }

    struct DropVaryings
    {
        float4 positionCS : SV_POSITION;
        float2 local : TEXCOORD0;                       // (along, across) of the pixel from the centre, frame-height units
        nointerpolation float4 shape : TEXCOORD1;       // x radius, y peak height, z stretch, w sag
        nointerpolation float4 seedTerms : TEXCOORD2;   // x sin(seed), y cos(seed), z sin(1.7 seed), w cos(1.7 seed)
    };

    DropVaryings VertDrop(uint vertexID : SV_VertexID)
    {
        VisorRainGpuDrop drop = _VisorRainDrops[vertexID / 6];
        float2 corner = VisorQuadCorners[vertexID % 6];
        // The unit pointing (cos angle, sin angle) and the twin's across axis: across = dx dirY - dy dirX.
        float dirX;
        float dirY;
        sincos(drop.angle, dirY, dirX);
        float2 alongAxis = float2(dirX, dirY);
        float2 acrossAxis = float2(dirY, -dirX);
        // The widest the outline reaches (both lobes and the sag at their peaks), with the margin: that far ahead and
        // across, and that far times the stretch behind, where a run is drawn out.
        float reach = drop.radius * (1.0 + VisorLobeA + VisorLobeB + abs(drop.sag)) * VisorQuadMargin;
        float along = corner.y < 0.0 ? -reach * max(drop.stretch, 1.0) : reach;
        float across = corner.x * reach;
        float2 offset = alongAxis * along + acrossAxis * across;

        // VisorRainLookModel.SeedTerms, once per vertex.
        float sinSeed;
        float cosSeed;
        float sinSeed17;
        float cosSeed17;
        sincos(drop.seed, sinSeed, cosSeed);
        sincos(VisorLobeBSeedFactor * drop.seed, sinSeed17, cosSeed17);

        DropVaryings output;
        output.positionCS = VisorSimToClip(drop.pos + VisorHeightUnitsToUv(offset));
        output.local = float2(along, across);
        output.shape = float4(drop.radius, drop.height, drop.stretch, drop.sag);
        output.seedTerms = float4(sinSeed, cosSeed, sinSeed17, cosSeed17);
        return output;
    }

    // VisorRainLookModel.DropHeightTrigFree: peak x sqrt(1 - (d / r(a))^2), 0 outside the outline r(a). Behind the centre
    // (along < 0) the distance is shrunk by the stretch, which draws a run out behind. cos a and sin a come from the
    // unit offset and the lobes from the multiple-angle identities, so the pixel needs no atan2, sin or cos.
    float4 FragDrop(DropVaryings input) : SV_Target
    {
        float radius = input.shape.x;
        float peak = input.shape.y;
        float along = input.local.x;
        float across = input.local.y;
        if (along < 0.0)
            along /= input.shape.z;

        float d2 = along * along + across * across;
        float h;
        if (!(d2 > 0.0))
        {
            h = radius > 0.0 ? peak : 0.0; // the centre: the dome's peak whatever the outline
        }
        else
        {
            float inv = rsqrt(d2);
            float cs = along * inv; // cos a
            float sn = across * inv; // sin a
            float cos2 = cs * cs - sn * sn;
            float sin2 = 2.0 * cs * sn;
            float cos3 = cs * (4.0 * cs * cs - 3.0);
            float sin3 = sn * (3.0 - 4.0 * sn * sn);
            float lobeA = cos2 * input.seedTerms.y - sin2 * input.seedTerms.x; // cos(2a + seed)
            float lobeB = cos3 * input.seedTerms.w - sin3 * input.seedTerms.z; // cos(3a + 1.7 seed)
            float outline = radius * (1.0 + VisorLobeA * lobeA + VisorLobeB * lobeB + input.shape.w * cs);
            h = outline > 0.0 ? peak * sqrt(saturate(1.0 - d2 / (outline * outline))) : 0.0;
        }
        return float4(h, h, h, h);
    }

    struct TrailVaryings
    {
        float4 positionCS : SV_POSITION;
        float2 local : TEXCOORD0;                           // x along the segment from a, y across it, both in radii
        nointerpolation float2 lengthHeight : TEXCOORD1;    // x the segment length in radii, y the stamp height
    };

    TrailVaryings VertTrail(uint vertexID : SV_VertexID)
    {
        VisorRainGpuTrail trail = _VisorRainTrails[vertexID / 6];
        float2 corner = VisorQuadCorners[vertexID % 6];
        float radius = max(trail.radius, 1e-6);
        // The segment in frame-height units.
        float2 ab = float2((trail.b.x - trail.a.x) * _VisorAspect, trail.b.y - trail.a.y);
        float len = length(ab);
        float2 along = len > 1e-6 ? ab / len : float2(0.0, 1.0);
        float2 across = float2(along.y, -along.x);
        float lengthInRadii = len / radius;
        // The quad covers the segment plus one radius (and the margin) at both ends and on both sides.
        float alongInRadii = corner.y < 0.0 ? -VisorQuadMargin : lengthInRadii + VisorQuadMargin;
        float acrossInRadii = corner.x * VisorQuadMargin;
        float2 offset = (along * alongInRadii + across * acrossInRadii) * radius;

        TrailVaryings output;
        output.positionCS = VisorSimToClip(trail.a + VisorHeightUnitsToUv(offset));
        output.local = float2(alongInRadii, acrossInRadii);
        output.lengthHeight = float2(lengthInRadii, trail.height);
        return output;
    }

    // A capsule cap: height x sqrt(1 - (dist / radius)^2), dist the distance to the segment.
    float4 FragTrail(TrailVaryings input) : SV_Target
    {
        float along = input.local.x;
        float beyond = along - clamp(along, 0.0, input.lengthHeight.x);
        float d2 = beyond * beyond + input.local.y * input.local.y;
        float h = input.lengthHeight.y * sqrt(saturate(1.0 - d2));
        return float4(h, h, h, h);
    }

    struct FullScreenVaryings
    {
        float4 positionCS : SV_POSITION;
    };

    FullScreenVaryings VertFullScreen(uint vertexID : SV_VertexID)
    {
        FullScreenVaryings output;
        output.positionCS = GetFullScreenTriangleVertexPosition(vertexID);
        return output;
    }

    // Multiplied into the destination by Blend DstColor Zero: trail *= keep.
    float4 FragDecay(FullScreenVaryings input) : SV_Target
    {
        return float4(_VisorTrailKeep, _VisorTrailKeep, _VisorTrailKeep, _VisorTrailKeep);
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" }

        Pass
        {
            Name "VisorRainDrops"

            ZWrite Off
            ZTest Always
            Cull Off
            BlendOp Max
            Blend One One

            HLSLPROGRAM
            #pragma vertex VertDrop
            #pragma fragment FragDrop
            #pragma target 4.5
            #pragma only_renderers d3d11 vulkan metal
            ENDHLSL
        }

        Pass
        {
            Name "VisorRainTrail"

            ZWrite Off
            ZTest Always
            Cull Off
            BlendOp Max
            Blend One One

            HLSLPROGRAM
            #pragma vertex VertTrail
            #pragma fragment FragTrail
            #pragma target 4.5
            #pragma only_renderers d3d11 vulkan metal
            ENDHLSL
        }

        Pass
        {
            Name "VisorRainDecay"

            ZWrite Off
            ZTest Always
            Cull Off
            Blend DstColor Zero

            HLSLPROGRAM
            #pragma vertex VertFullScreen
            #pragma fragment FragDecay
            #pragma target 4.5
            #pragma only_renderers d3d11 vulkan metal
            ENDHLSL
        }
    }

    Fallback Off
}
