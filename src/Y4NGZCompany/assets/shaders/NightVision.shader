// LethalCCTV — Phase 1.7b night-vision shader (RT-writer-side bake).
//
// 0.0.7 rename: texture property is now _MainTex (was _UnlitColorMap in 0.0.6).
// Reason: this shader runs under Graphics.Blit(src, dst, material, pass) from
// the endCameraRendering hook. Graphics.Blit auto-binds source to the material's
// _MainTex and drives blit UVs assuming the fragment samples _MainTex. With the
// previous _UnlitColorMap name, manual SetTexture attached the texture but the
// fragment's sampler returned zero at blit time (verified in 0.0.6 probe:
// src.RGB had content, dst.RGB was zeroed, NOT a default copy — the material
// pass executed but sampled black). _MainTex matches what Blit expects.
//
// Processing (order is load-bearing — see the notes on each step):
//   1.  Curvature      — barrel-warp uv about the frame center BEFORE anything
//                        samples, and build an out-of-bounds mask from the
//                        warped uv. The mask is multiplied in at the very end
//                        so warped corners go black instead of clamp-smearing.
//   2.  FlipY          — applied to the warped uv (symmetric in y, so warp and
//                        flip commute; this ordering keeps the mask valid).
//   3.  Chromatic aberration — three taps at uv+off / uv / uv-off, where off
//                        grows radially from the center.
//   4.  Grayscale      — desaturate EACH TAP INDEPENDENTLY, then compose
//                        float3(tapR.r, tapG.g, tapB.b). Doing it in this order
//                        is what makes the aberration survive the mod's default
//                        grayscale mode: each tap collapses to (y,y,y) with its
//                        OWN luminance, so composing yields three different
//                        luminances in the three channels — a visible fringe on
//                        edges. Desaturating AFTER composing would average the
//                        split back out and the aberration would do nothing.
//   5.  Gain           — multiply, saturate to [0, 1].
//   6.  Scanlines      — fine sine + coarse bands.
//   7.  Interlace      — alternating row-pair field, dimmed field toggles ~12 Hz.
//   8.  Roll bar       — soft additive bright band drifting through the frame.
//   9.  Vignette       — radial falloff.
//   10. Noise          — per-pixel hash, re-rolled 24x/s; plus sparse dropout
//                        specks (blown/dead pixels) re-rolled 8x/s.
//   11. Tint + out-of-bounds mask, opaque alpha (1.0).
//
// Every analog knob is a no-op at 0: with _CurvatureStrength, _ChromaAberration,
// _RollBarStrength, _InterlaceStrength and _DropoutStrength all zero the fragment
// reproduces the pre-0.0.11 output bit-for-bit.
//
// _VhsPhase is driven from NightVisionBaker with Time.unscaledTime and is the
// sole animation clock for scanline crawl, interlace, roll bar, noise and dropout.
//
// Compile via a Unity Editor with HDRP installed, pack as
// "lethalcctv-nightvision.shaderbundle" (asset name: "LethalCCTV/NightVision"),
// drop next to LethalCCTV.dll. See NightVisionShader.cs for loader contract.

Shader "LethalCCTV/NightVision"
{
    Properties
    {
        [MainTexture] _MainTex ("Texture", 2D) = "white" {}
        _Gain ("Brightness Gain", Float) = 2.0
        _GrayscaleEnabled ("Grayscale Enabled (1=on, 0=off)", Float) = 1.0
        _FlipY ("Flip Y (1=on, 0=off)", Float) = 1.0
        _ColorRetention ("Color Retention", Range(0, 1)) = 0.35
        _ScanlineStrength ("Scanline Strength", Range(0, 1)) = 0.055
        _NoiseStrength ("Noise Strength", Range(0, 1)) = 0.018
        _VignetteStrength ("Vignette Strength", Range(0, 1)) = 0.12
        _VhsPhase ("VHS Phase", Float) = 0.0
        _ChromaAberration ("Chromatic Aberration", Range(0, 4)) = 0.25
        _RollBarStrength ("Roll Bar Strength", Range(0, 1)) = 0.10
        _RollBarSpeed ("Roll Bar Speed", Range(0, 2)) = 0.12
        _CurvatureStrength ("CRT Curvature", Range(0, 1)) = 0.12
        _InterlaceStrength ("Interlace Strength", Range(0, 1)) = 0.06
        _DropoutStrength ("Dropout Strength", Range(0, 1)) = 0.04
        _Tint ("Tint (reserved; default white)", Color) = (1, 1, 1, 1)
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "HDRenderPipeline"
            "Queue" = "Geometry"
        }

        Pass
        {
            Name "ForwardOnly"
            Tags { "LightMode" = "ForwardOnly" }

            // 0.0.10 — render-state for a Graphics.Blit fullscreen pass.
            // ZTest Always + ZWrite Off so the pass cannot be rejected by, or
            // contaminate, the depth attachment of the dst RT (Graphics.Blit
            // does not clear depth; the 0.0.9 sentinel probe proved fragments
            // were being discarded pre-fragment-stage, with ZTest LEqual
            // against an uncleared depth buffer one of two live mechanisms).
            // Cull Off / Blend Off were already correct.
            ZTest Always
            ZWrite Off
            Cull Off
            Blend Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 4.5
            #pragma only_renderers d3d11 playstation xboxone xboxseries vulkan metal switch

            // 0.0.10 — stripped HDRP's ShaderVariables.hlsl + SpaceTransforms.hlsl
            // when Vert moved off TransformObjectToHClip to a direct uv-derived
            // NDC emit (the camera-relative-matrix path was producing off-screen
            // verts under Graphics.Blit). Only Common.hlsl remains, supplying
            // TEXTURE2D / SAMPLER / CBUFFER_START / CBUFFER_END / SAMPLE_TEXTURE2D —
            // the only macros this pass still uses. Grep-verified at IMPLEMENT:
            // zero code references to any symbol provided by the dropped
            // includes after the Vert rewrite.
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float  _Gain;
                float  _GrayscaleEnabled;
                float  _FlipY;
                float  _ColorRetention;
                float  _ScanlineStrength;
                float  _NoiseStrength;
                float  _VignetteStrength;
                float  _VhsPhase;
                float  _ChromaAberration;
                float  _RollBarStrength;
                float  _RollBarSpeed;
                float  _CurvatureStrength;
                float  _InterlaceStrength;
                float  _DropoutStrength;
                float4 _Tint;
            CBUFFER_END

            // The display RTs are 768x432 (QuadMonitor). Both constants below are
            // expressed against that so the pixel math in the comments is real.
            #define NV_RT_WIDTH   768.0
            #define NV_RT_HEIGHT  432.0

            // Chromatic-aberration uv scale. off = (uv - 0.5) * _ChromaAberration * this,
            // so at the frame corner (|uv - 0.5| = 0.5) with the default 0.25 the split is
            // 0.5 * 0.25 * 0.016 = 0.002 uv = ~1.5 px horizontally / ~0.9 px vertically.
            // That is the smallest split that still reads as a fringe rather than as
            // filtering slop; the Range(0, 4) on the property takes it to ~24 px at max.
            #define NV_CHROMA_UV_SCALE 0.016

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
            };

            // 0.0.10 — V3 direct-NDC emit. Derive clip-space position from the
            // uv channel (Graphics.Blit canonically populates TEXCOORD0 with
            // [0,1] regardless of the underlying blit mesh's positionOS range,
            // so this is robust against the [-0.5, 0.5] vs [0, 1] question
            // that a positionOS-based mapping would have to answer). _MainTex_ST
            // multiply dropped — Graphics.Blit sets _MainTex_ST to (1,1,0,0)
            // for the auto-bound source; the multiply would be a no-op at best
            // and a source of confusion if any caller ever overrode _MainTex_ST.
            // _MainTex_ST stays declared in the cbuffer for SRP-Batcher layout
            // stability; it's just no longer sampled in the vertex stage.
            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionCS = float4(IN.uv * 2.0 - 1.0, 0.0, 1.0);
                OUT.uv = IN.uv;
                return OUT;
            }

            // Rec.601 luminance (NTSC), applied per tap. Branch hardware-friendly:
            // predicated select, no dynamic branch.
            float3 NvDesaturate(float3 rgb)
            {
                float y = dot(rgb, float3(0.299, 0.587, 0.114));
                float3 desat = lerp(float3(y, y, y), rgb, saturate(_ColorRetention));
                return lerp(rgb, desat, step(0.5, _GrayscaleEnabled));
            }

            float4 Frag(Varyings IN) : SV_Target
            {
                float2 uv = IN.uv;

                // --- 1. Curvature -------------------------------------------------
                // Barrel warp about the center: the sampled region expands toward the
                // corners, so the image bulges and the corners fall outside [0,1].
                // Exactly identity at _CurvatureStrength = 0.
                float2 centeredWarp = uv * 2.0 - 1.0;
                centeredWarp *= 1.0 + saturate(_CurvatureStrength) * dot(centeredWarp, centeredWarp);
                uv = centeredWarp * 0.5 + 0.5;

                // Out-of-bounds mask. Both feathers live entirely OUTSIDE [0,1], so
                // the mask is exactly 1.0 across the whole frame when curvature is 0 —
                // no phantom dark border on the first/last row when the effect is off.
                float2 obLo = smoothstep(-0.004, 0.0, uv);
                float2 obHi = smoothstep(1.004, 1.0, uv);
                float oob = obLo.x * obLo.y * obHi.x * obHi.y;

                // --- 2. FlipY -----------------------------------------------------
                uv.y = lerp(uv.y, 1.0 - uv.y, step(0.5, _FlipY));

                // --- 3. Chromatic aberration --------------------------------------
                float2 chromaOff = (uv - 0.5) * _ChromaAberration * NV_CHROMA_UV_SCALE;
                float4 tapR = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv + chromaOff);
                float4 tapG = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv);
                float4 tapB = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv - chromaOff);

                // --- 4. Grayscale, per tap, THEN compose --------------------------
                float3 desatR = NvDesaturate(tapR.rgb);
                float3 desatG = NvDesaturate(tapG.rgb);
                float3 desatB = NvDesaturate(tapB.rgb);
                float3 rgb = float3(desatR.r, desatG.g, desatB.b);

                // --- 5. Gain ------------------------------------------------------
                rgb = saturate(rgb * _Gain);

                // --- 6. Scanlines -------------------------------------------------
                float scanFine = 0.5 + 0.5 * sin(uv.y * 1250.0 + _VhsPhase * 7.0);
                float scanCoarse = step(0.5, frac(uv.y * 360.0 + _VhsPhase * 0.35));
                float scanMask = 1.0 - saturate(_ScanlineStrength) * ((1.0 - scanFine) * 0.70 + scanCoarse * 0.30);
                rgb *= scanMask;

                // --- 7. Interlace -------------------------------------------------
                // One-pixel row parity at 432 px height; the dimmed field alternates
                // ~12x/s. Deliberately well under the 24 Hz bake throttle so the two
                // rates cannot beat against each other into a slow visible pulse.
                float rowParity = step(0.5, frac(uv.y * (NV_RT_HEIGHT * 0.5)));
                float fieldPhase = step(0.5, frac(_VhsPhase * 12.0));
                rgb *= 1.0 - saturate(_InterlaceStrength) * abs(rowParity - fieldPhase);

                // --- 8. Roll bar (additive) ---------------------------------------
                // Wrapped distance to a drifting band center, eased to a soft edge.
                // Half-width 1/11 of frame height => the band reads as ~18% tall.
                float rollCenter = frac(_VhsPhase * _RollBarSpeed);
                float rollDist = abs(frac(uv.y - rollCenter + 0.5) - 0.5);
                float rollBand = saturate(1.0 - rollDist * 11.0);
                rollBand = rollBand * rollBand * (3.0 - 2.0 * rollBand);
                rgb += rollBand * saturate(_RollBarStrength);

                // --- 9. Vignette --------------------------------------------------
                float2 centered = uv * 2.0 - 1.0;
                float vignette = 1.0 - dot(centered, centered) * saturate(_VignetteStrength);
                rgb *= saturate(vignette);

                // --- 10. Noise + dropout ------------------------------------------
                float n = frac(sin(dot(uv * float2(NV_RT_WIDTH, NV_RT_HEIGHT) + floor(_VhsPhase * 24.0), float2(12.9898, 78.233))) * 43758.5453);
                rgb += (n - 0.5) * saturate(_NoiseStrength);

                // Sparse dead/hot pixels on a 4x4-px cell grid (192x108 = 20736 cells),
                // re-rolled 8x/s. At the default 0.04 the hit probability is 1.2e-3,
                // i.e. ~25 specks on screen at a time. step(1.0, frac(...)) is always 0
                // when _DropoutStrength is 0, so the effect switches fully off.
                float2 speckCell = floor(uv * float2(NV_RT_WIDTH * 0.25, NV_RT_HEIGHT * 0.25));
                float speckHash = frac(sin(dot(speckCell + floor(_VhsPhase * 8.0) * 17.0, float2(39.3468, 11.1350))) * 24634.6345);
                float speck = step(1.0 - saturate(_DropoutStrength) * 0.03, speckHash);
                float speckBright = step(0.5, frac(speckHash * 91.7));
                rgb = lerp(rgb, float3(speckBright, speckBright, speckBright), speck);

                // --- 11. Tint + out-of-bounds mask --------------------------------
                rgb *= _Tint.rgb;
                rgb *= oob;

                return float4(saturate(rgb), 1.0);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
