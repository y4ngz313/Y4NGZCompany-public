// #1789 W5-B, #1882 R6-B: the visor blood canvas paint for the Y4NGZUI visor post-process Blood stage (VisorBloodStage).
// The stage draws it with HDUtils.DrawFullScreen (DrawProcedural, 3 vertices, no mesh) into the next canvas while
// reading the previous one, so the vertex stage builds the triangle from SV_VertexID. One pass (index 0), no keywords:
// the variant set is exactly one program per graphics API. Properties are set through a MaterialPropertyBlock; every
// tuning value comes from VisorBloodModel through them, none is written here (only two literals of the commit are:
// 0.6, VisorBloodModel.AgeResetShare, and 1e-4, VisorBloodModel.ShareFloor; change each together with its constant).
// VisorBloodModel holds the CPU twin of this pass (the height uv helper is VisorBloodModel.RainHeightCoordinate).
//
// Canvas (R16G16B16A16_SFloat, frame size, in helmet space: uv 0..1 over the helmet at rest): R = kept thickness,
// G = age in seconds (a cleared canvas is (0, 99, 0, 0)), B = live bead (rebuilt every frame from the moving runs only,
// so a moving bead never smears along its path), A = creature share of the colour (0 human red, 1 the creature's).
// The pass's own uv is the helmet uv: each pixel takes its texel centre from SV_Position, which is the canvas's sampling
// uv on every renderer here (v = 0 the bottom of the frame, as GetFullScreenTriangleTexCoord gives it). Stamp positions
// are in frame heights, (u x aspect, v), y up.
//
// Reads per pixel, at most 14: the rain height 1 (helmet space, through RainHeightUv), the previous canvas 1 (linear,
// straight above this texel, where the rain carries the blood down from; zero from above the top row), one map per map
// stamp. Runs read nothing.
//
// Stamps (_BloodStampA / B / C, BLOOD_MAX_STAMPS entries, the first _BloodFrame.w applied in order):
//   map, B.x = 0: A = (centre x, centre y, scale in frame heights, rotation of the map's +X, radians counter-clockwise
//     from +x), B = (0, map index 0..5, strength, front), C = (mix, 0, 0, 0). The map (R thickness, G arrival order,
//     0 first) fills each texel over the soft width once the front has passed its order.
//   run, B.x = 1 moving or 2 at rest: A = (x0, y0, x1, y1), the head's step from (x0, y0) to (x1, y1), B = (1 or 2, trail
//     half width, trail thickness, bead radius), C = (mix, bead flatness, bead thickness, 0). A moving run keeps its
//     trail (a capsule over the step) and draws its bead live; a run at rest keeps its bead as well, with nothing live.
//   mix is 1 for creature blood, 0 for human red.
Shader "Hidden/Y4NGZ/Visor/BloodPaint"
{
    Properties
    {
        [NoScaleOffset] _BloodCanvas ("Previous canvas (R thickness, G age s, B live bead, A creature share)", 2D) = "black" {}
        [NoScaleOffset] _BloodRainHeight ("Rain height (red, helmet space)", 2D) = "black" {}
        [NoScaleOffset] _BloodMap0 ("Map impact-1 (R thickness, G order)", 2D) = "black" {}
        [NoScaleOffset] _BloodMap1 ("Map impact-2 (R thickness, G order)", 2D) = "black" {}
        [NoScaleOffset] _BloodMap2 ("Map impact-heavy (R thickness, G order)", 2D) = "black" {}
        [NoScaleOffset] _BloodMap3 ("Map spray-fine (R thickness, G order)", 2D) = "black" {}
        [NoScaleOffset] _BloodMap4 ("Map spray-mixed (R thickness, G order)", 2D) = "black" {}
        [NoScaleOffset] _BloodMap5 ("Map spray-heavy (R thickness, G order)", 2D) = "black" {}
        _BloodFrame ("Frame (x aspect, y height in pixels, z map texels, w stamp count)", Vector) = (0, 0, 0, 0)
        _BloodStep ("Step (x age step s, y dt s, z p = dt x 60, w age cap s)", Vector) = (0, 0, 0, 0)
        _BloodWear ("Wear (x start s, y per thickness s, z rate per s, w age reset gain)", Vector) = (0, 0, 0, 0)
        _BloodRain ("Rain (x low, y high, z erase per s, w drag per s)", Vector) = (0, 0, 0, 0)
        _BloodRainSag ("Rain sag on wet glass, frame heights per s", Float) = 0
        _BloodArrive ("Arrive (x front soft width, y dome floor, z bead tail, w live share gain)", Vector) = (0, 0, 0, 0)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" }

        Pass
        {
            Name "VisorBloodPaint"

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

            // VisorBloodSimModel.MaxStamps: the array length the stage sets every frame.
            #define BLOOD_MAX_STAMPS 12

            TEXTURE2D(_BloodCanvas);
            TEXTURE2D(_BloodRainHeight);
            TEXTURE2D(_BloodMap0);
            TEXTURE2D(_BloodMap1);
            TEXTURE2D(_BloodMap2);
            TEXTURE2D(_BloodMap3);
            TEXTURE2D(_BloodMap4);
            TEXTURE2D(_BloodMap5);
            SAMPLER(sampler_LinearClamp);
            SAMPLER(sampler_TrilinearClamp);

            CBUFFER_START(UnityPerMaterial)
                float4 _BloodFrame;
                float4 _BloodStep;
                float4 _BloodWear;
                float4 _BloodRain;
                float4 _BloodArrive;
                float _BloodRainSag;
            CBUFFER_END

            // Property-block arrays, set at their full length every frame.
            float4 _BloodStampA[BLOOD_MAX_STAMPS];
            float4 _BloodStampB[BLOOD_MAX_STAMPS];
            float4 _BloodStampC[BLOOD_MAX_STAMPS];

            // The pass reads its own texel from SV_Position, so the vertex stage hands on the position only.
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings Vert(uint vertexID : SV_VertexID)
            {
                Varyings output;
                output.positionCS = GetFullScreenTriangleVertexPosition(vertexID);
                return output;
            }

            // VisorBloodModel.RainHeightCoordinate: the rain height is published in helmet space, as the canvas is, so it is
            // read at the helmet uv itself and follows the helmet.
            float2 RainHeightUv(float2 helmetUv)
            {
                return helmetUv;
            }

            // x^p for a once-per-step rule restated per second (p = dt x 60, 1 at 60 frames a second): 0 for a zero base,
            // 1 when p is 0 or less (the rule then leaves the canvas as it is), so neither case can give a NaN.
            float StepPow(float x, float p)
            {
                float raised = pow(max(x, 1e-20), max(p, 1e-6));
                return p > 0.0 ? (x > 0.0 ? raised : 0.0) : 1.0;
            }

            // A run's cross-section at distance d from its axis, radius r: a low dome (the floor share at the contact line,
            // full at the axis), antialiased over one pixel at its edge.
            float Dome(float d, float r)
            {
                float t = d / max(r, 1e-9);
                float q = saturate(1.0 - t * t);
                return (_BloodArrive.y + (1.0 - _BloodArrive.y) * sqrt(q)) * saturate((r - d) * _BloodFrame.y + 0.5);
            }

            // One read of map `index` (0..5, VisorBloodMaps order): (R thickness, G arrival order). Real branches on the
            // index, which is the same for every pixel of a stamp, so only the indexed map is read.
            float2 BloodMap(float index, float2 local, float lod)
            {
                float2 map = float2(0.0, 0.0);
                [branch] if (index < 2.5)
                {
                    [branch] if (index < 0.5)
                        map = SAMPLE_TEXTURE2D_LOD(_BloodMap0, sampler_TrilinearClamp, local, lod).rg;
                    else
                    {
                        [branch] if (index < 1.5)
                            map = SAMPLE_TEXTURE2D_LOD(_BloodMap1, sampler_TrilinearClamp, local, lod).rg;
                        else
                            map = SAMPLE_TEXTURE2D_LOD(_BloodMap2, sampler_TrilinearClamp, local, lod).rg;
                    }
                }
                else
                {
                    [branch] if (index < 3.5)
                        map = SAMPLE_TEXTURE2D_LOD(_BloodMap3, sampler_TrilinearClamp, local, lod).rg;
                    else
                    {
                        [branch] if (index < 4.5)
                            map = SAMPLE_TEXTURE2D_LOD(_BloodMap4, sampler_TrilinearClamp, local, lod).rg;
                        else
                            map = SAMPLE_TEXTURE2D_LOD(_BloodMap5, sampler_TrilinearClamp, local, lod).rg;
                    }
                }
                return map;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float aspect = _BloodFrame.x;
                float heightPixels = _BloodFrame.y;
                float dt = _BloodStep.y;
                float p = _BloodStep.z;

                // 1. This texel's helmet uv, its exact centre (a linear read there returns the texel itself), and its place
                //    in frame heights, y up. The canvas is aspect x height texels wide.
                float2 helmetUv = input.positionCS.xy / float2(round(aspect * heightPixels), heightPixels);
                float2 at = float2(helmetUv.x * aspect, helmetUv.y);

                // 2. Rain: the levelled water height under this texel; blood under it is carried down (drag under water,
                //    sag on wet glass) and thin blood is washed out.
                float height = SAMPLE_TEXTURE2D_LOD(_BloodRainHeight, sampler_LinearClamp, RainHeightUv(helmetUv), 0).r;
                float level = saturate((height - _BloodRain.x) / max(_BloodRain.y - _BloodRain.x, 1e-4));
                float shift = (_BloodRain.w * level + _BloodRainSag) * dt;

                // 3. The previous canvas `shift` frame heights straight above (one linear read): blood sags down the glass
                //    along gravity. Nothing comes in from above the top row, where the read is zero in every channel.
                float2 from = helmetUv + float2(0.0, shift);
                float4 prev = SAMPLE_TEXTURE2D_LOD(_BloodCanvas, sampler_LinearClamp, from, 0) * step(from.y, 1.0);
                float thickness = prev.r;
                float age = prev.g;
                float share = prev.a;

                // 4. The rain washes thin blood out; then the blood wears away once its age passes the start, later for
                //    thick blood, so thin parts go first.
                thickness = max(0.0, thickness - level * _BloodRain.z * dt);
                thickness = max(0.0, thickness
                    - _BloodWear.z * dt * smoothstep(0.0, 1.0, age - _BloodWear.x - _BloodWear.y * thickness));

                // 5. Age, by the CPU's step (whole 1/64 s), up to the cap.
                age = min(age + _BloodStep.x, _BloodStep.w);

                // 6. This frame's stamps, in order. The live bead is rebuilt from them alone.
                float liveBead = 0.0;
                int count = (int)_BloodFrame.w;
                [loop]
                for (int i = 0; i < BLOOD_MAX_STAMPS; i++)
                {
                    if (i >= count)
                        break;

                    float4 a = _BloodStampA[i];
                    float4 b = _BloodStampB[i];
                    float4 c = _BloodStampC[i];
                    float kept = 0.0;
                    float live = 0.0;

                    if (b.x < 0.5)
                    {
                        // Map: the offset from the centre turned into the map's own axes (by -rotation); outside the
                        // map nothing is read. A texel fills over the soft width once the front has passed its order.
                        float2 d = at - a.xy;
                        float sn;
                        float cs;
                        sincos(a.w, sn, cs);
                        float scale = max(a.z, 1e-5);
                        float2 local = float2(cs * d.x + sn * d.y, cs * d.y - sn * d.x) / scale + 0.5;
                        [branch] if (all(local >= 0.0) && all(local <= 1.0))
                        {
                            float lod = log2(max(_BloodFrame.z / max(scale * heightPixels, 1e-4), 1.0));
                            float2 map = BloodMap(b.y, local, lod);
                            kept = map.r * b.z * smoothstep(0.0, max(_BloodArrive.x, 1e-4), b.w - map.g);
                        }
                    }
                    else
                    {
                        // Run: the trail is a capsule over the head's step; the bead at the head is rounder below and
                        // drawn out above (the tail), and its flatness widens it into a pool. No read.
                        float2 head = a.zw;
                        float2 travel = head - a.xy;
                        float along = saturate(dot(at - a.xy, travel) / max(dot(travel, travel), 1e-12));
                        float trail = b.y > 0.0 ? b.z * Dome(length(at - (a.xy + travel * along)), b.y) : 0.0;
                        float2 e = at - head;
                        e.x /= max(c.y, 1e-4);
                        e.y = e.y > 0.0 ? e.y / max(_BloodArrive.z, 1e-4) : e.y;
                        float drop = b.w > 0.0 ? c.z * Dome(length(e), b.w) : 0.0;
                        bool moving = b.x < 1.5;
                        kept = moving ? trail : max(trail, drop);
                        live = moving ? drop : 0.0;
                    }

                    // 7. Commit. Each rule acts once per 1/60 s step, restated per second through the power p. The kept
                    //    blood takes its share of the colour by thickness, and blood at least 0.6 as thick as what is
                    //    there moves the age toward 0 (fresh blood); both use the thickness before this stamp. The live
                    //    bead takes the share too. The thickness is the thicker of the two.
                    float stampMix = c.x;
                    float toMix = kept > 1e-4 ? 1.0 - StepPow(thickness / max(thickness + kept, 1e-6), p) : 0.0;
                    share = lerp(share, stampMix, toMix);
                    age *= StepPow(1.0 - saturate(_BloodWear.w * kept) * step(0.6 * thickness, kept), p);
                    share += (stampMix - share) * (1.0 - StepPow(1.0 - saturate(_BloodArrive.w * live), p));
                    thickness = max(thickness, kept);
                    liveBead = max(liveBead, live);
                }

                return float4(thickness, age, liveBead, share);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
