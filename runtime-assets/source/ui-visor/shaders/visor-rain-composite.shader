// #1789 W5-R, #1882 R6-R: the rain composite of the Y4NGZUI visor post-process (VisorRainStage): water on the glass
// bends the live frame. The host draws it with HDUtils.DrawFullScreen (DrawProcedural, 3 vertices, no mesh), so the
// vertex stage builds the triangle from SV_VertexID. One pass (index 0), no keywords: the variant set is exactly one
// program per graphics API.
// Term for term VisorRainLookModel.Composite on flat glass under a white key with the helmet at rest
// (visor-glass-field.hlsl: a black _VisorGlassField, _VisorKeyColor.rgb 1, _Y4HelmetRig 0), the CPU twin a GPU check
// compares with pixel by pixel. The water sits on the curved helmet glass and rides the helmet's sway: the levelled
// height (large drops and their trails) and the bead tile (many small fixed beads, each shown once the local wetness
// passes its threshold and gone once the drying passes it) are read at the pixel's place on the helmet at rest
// (VisorRigHelmetUv) through the glass warp (VisorGlassWarp), so the water foreshortens toward the frame. A drop bends
// the view by the slope of its height, a fine bead by its tile slope, both more toward the frame (VisorGlassBend); where
// the bent read would land on the helmet the bend turns round. Both get a dark ring where they are steep, in full on the
// side facing away from the scene key light; a rim light on the side facing it that brightens what they show by a share
// (with a floor, so it reads in the dark); and a glint toward the key that grows with the brightness of what they show.
// Ring side, rim light and glint come from their normal turned with the glass under them (VisorGlassNormal, its lean
// mirrored toward the frame), and the light is tinted by the key's colour. Nothing is drawn on the helmet: the rim mask
// (_VisorRimMask red, 1 there) is read at screen UV like the frame through VisorRimMaskAt, which inside the lip band
// averages it along the helmet's edge so the half-size mask's raster steps do not show on water at the edge.
// Reads per pixel (2 / 3 / 6 / 10, plus the glass field's): the frame and the height always; the tile while the bead
// layer is on; with no water and no bead here the frame is returned exactly, alpha included; otherwise the rim at the
// bent position, the bent frame and the rim here, plus the four height neighbours only where the height here is above 0.
// Inside the lip band each rim read is VisorRimMaskAt's (2, or 2 more than its edge reads at the edge itself).
// Alpha is the frame's.
// Every map is fixed-size with UV scale (1, 1). Properties are set through a MaterialPropertyBlock, the glass field and
// the key light are globals; vectors are Vectors, not Colors, so the values reach the shader unchanged in linear colour
// space.
Shader "Hidden/Y4NGZ/Visor/RainComposite"
{
    Properties
    {
        [NoScaleOffset] _VisorSource ("Frame", 2D) = "black" {}
        [NoScaleOffset] _VisorRainHeight ("Levelled rain height, helmet space (red)", 2D) = "black" {}
        [NoScaleOffset] _VisorRimMask ("Helmet rim mask (red)", 2D) = "black" {}
        [NoScaleOffset] _VisorRainTile ("Bead tile (rg slope, b threshold; Repeat, mips)", 2D) = "white" {}
        _VisorSourceTexel ("Frame texel (xy = 1 / size)", Vector) = (0, 0, 0, 0)
        _VisorRainTexel ("Height map texel (xy = 1 / size)", Vector) = (0, 0, 0, 0)
        _VisorAspect ("Frame aspect (width / height)", Float) = 1
        _VisorRainHelmet ("Helmet (offset u, offset v, scale, 0)", Vector) = (0, 0, 1, 0)
        _VisorRainWet ("Wet (wetness, dryness, bead layer on, tile mip)", Vector) = (0, 0, 0, 0)
        _VisorRainLens ("Lens (distortion, slope scale, tile bend, bend-full height)", Vector) = (0.2, 3, 0.18, 0.6)
        _VisorRainBead ("Beads (tile span, wipe, threshold softness, no-bead cut)", Vector) = (0.55, 14, 0.03, 0.985)
        _VisorRainRing ("Ring (from, to, dark, tile ring)", Vector) = (0.62, 0.97, 0.35, 0.85)
        _VisorRainGlint ("Glint (power, floor, luminance gain, light gain)", Vector) = (48, 0.12, 3, 2.5)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" }

        Pass
        {
            Name "VisorRainComposite"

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
            TEXTURE2D(_VisorRainHeight);
            TEXTURE2D(_VisorRimMask);
            TEXTURE2D(_VisorRainTile);
            SAMPLER(sampler_LinearClamp);
            SAMPLER(sampler_VisorRainTile); // the tile's own sampler state: its wrap (Repeat) and filter come from the texture

            CBUFFER_START(UnityPerMaterial)
                float4 _VisorSourceTexel;   // xy 1 / frame size, zw frame size
                float4 _VisorRainTexel;     // xy 1 / height map size, zw height map size
                float4 _VisorRainHelmet;    // x helmet offset u, y helmet offset v, z helmet scale (all sanitised), w unused
                float4 _VisorRainWet;       // x Wetness, y Dryness, z 1 = bead layer on (BeadLayerOn), w TileLod
                float4 _VisorRainLens;      // x Distortion, y slope scale (3 x stage height / 520), z TileBend, w BendFullHeight
                float4 _VisorRainBead;      // x TileSpan, y Wipe, z ThresholdSoftness, w NoBeadCut
                float4 _VisorRainRing;      // x RingFrom, y RingTo, z RingDark, w TileRing
                float4 _VisorRainGlint;     // x GlintPower, y GlintFloor, z GlintLuminanceGain, w LightGain
                float _VisorAspect;
            CBUFFER_END

            // VisorRainLookModel constants with no property slot.
            static const float VisorFootprintGain = 16.0;       // FootprintGain: water = saturate(height x this)
            static const float VisorDryFactor = 1.03;           // DryFactor: drying x this is the threshold beads dried below
            static const float VisorSteepCap = 0.999;           // SteepCap: the lit slope's length never reaches 1
            static const float VisorGlintSteepGain = 6.0;       // GlintSteepGain: the glint fades in as saturate(steep x this)
            static const float VisorRingSideFloor = 0.3;        // RingSideFloor: the ring's share on a drop's sides and its side facing the key
            static const float VisorKeySideFloor = 0.35;        // KeySideFloor: the key's lean across the screen counts as at least this long
            static const float VisorRimLight = 0.5;             // RimLight: the edge facing the key shows what is behind it up to this much brighter
            static const float VisorRimFloor = 0.08;            // RimFloor: the rim light brightens at least this colour
            static const float VisorWetnessBase = 0.65;         // WetnessBase
            static const float VisorWetnessPatchGain = 0.7;     // WetnessPatchGain
            static const float VisorTileFlat = 128.0 / 255.0;   // TileFlat: a flat tile slope channel
            static const float3 VisorLuma = float3(0.2126, 0.7152, 0.0722); // LumaR, LumaG, LumaB
            // The wetness patch's three waves (PatchKx1..3, PatchKy1..3, PatchPhase1..3): 20 rad per frame height at 15,
            // 75 and 135 degrees.
            static const float3 VisorPatchKx = float3(19.318517, 5.176381, -14.142136);
            static const float3 VisorPatchKy = float3(5.176381, 19.318517, 14.142136);
            static const float3 VisorPatchPhase = float3(0.7, 2.9, 4.4);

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

            // VisorRainLookModel.HelmetUv (VisorHelmetSpaceModel.HelmetCoordinate on both axes), as the fog composite's
            // HelmetUv: (screen - 0.5 - offset) / scale + 0.5. The stage sends the offset and the scale already sanitised.
            float2 HelmetUv(float2 uv)
            {
                return (uv - 0.5 - _VisorRainHelmet.xy) / _VisorRainHelmet.z + 0.5;
            }

            // The levelled height at a helmet UV. Outside 0..1 the clamp sampler meets the zeroed border ring of the
            // levels pass, so it reads 0.
            float Height(float2 hUv)
            {
                return SAMPLE_TEXTURE2D_LOD(_VisorRainHeight, sampler_LinearClamp, hUv, 0).r;
            }

            // VisorRainLookModel.ClampToTexelCentres on both axes: [0.5 texel, 1 - 0.5 texel] of the frame.
            float2 ClampToTexelCentres(float2 uv)
            {
                float2 low = 0.5 * _VisorSourceTexel.xy;
                return clamp(uv, low, 1.0 - low);
            }

            // VisorRainLookModel.TileUv: (hu x aspect, hv) / tile span, fixed on the helmet.
            float2 TileUv(float2 hUv)
            {
                return float2(hUv.x * _VisorAspect, hUv.y) / _VisorRainBead.x;
            }

            // VisorRainLookModel.TileSlope on both slope channels: (value - 128/255) x 2, so a flat texel is exactly 0.
            float2 TileSlope(float2 value)
            {
                return (value - VisorTileFlat) * 2.0;
            }

            // VisorRainLookModel.Patch: three sines of the helmet position in frame heights, 0.5 + (s1 + s2 + s3) / 6.
            float Patch(float2 hUv)
            {
                float x = hUv.x * _VisorAspect;
                float y = hUv.y;
                float3 s = sin(VisorPatchKx * x + VisorPatchKy * y + VisorPatchPhase);
                return 0.5 + (s.x + s.y + s.z) / 6.0;
            }

            // VisorRainLookModel.LocalWetness: wetness x (0.65 + 0.7 x patch).
            float LocalWetness(float wetness, float patchValue)
            {
                return wetness * (VisorWetnessBase + VisorWetnessPatchGain * patchValue);
            }

            // VisorRainLookModel.There: how much of a fine bead with this threshold shows. In once the local wetness
            // passes the threshold, out once the drying passes it, never from the no-bead cut up, wiped by the height.
            float There(float threshold, float localWetness, float dryness, float h)
            {
                float softness = _VisorRainBead.z;
                float wetIn = smoothstep(-softness, softness, localWetness - threshold);
                float dryOut = smoothstep(-softness, softness, threshold - dryness * VisorDryFactor);
                float bead = threshold < _VisorRainBead.w ? 1.0 : 0.0;
                return wetIn * dryOut * bead * (1.0 - saturate(h * _VisorRainBead.y));
            }

            // VisorRainLookModel.RingShape: where a lit slope of length steep is steep enough for the ring and the rim light;
            // a fine bead's is the tile ring share.
            float RingShape(float steep, float there)
            {
                return smoothstep(_VisorRainRing.x, _VisorRainRing.y, steep) * (1.0 - (1.0 - _VisorRainRing.w) * there);
            }

            // VisorRainLookModel.KeySide: how much a lean across the screen faces the key's, -1 (away) to 1; the key's lean
            // counts as at least VisorKeySideFloor long. 0 for no lean.
            float KeySide(float2 lean, float3 key)
            {
                float keyLength = max(sqrt(dot(key.xy, key.xy)), VisorKeySideFloor);
                return dot(lean, key.xy) / max(sqrt(dot(lean, lean)) * keyLength, 1e-9);
            }

            // The lit normal (lit, litZ) turned from flat glass onto the glass under the pixel (reoriented normal blending, so
            // it stays unit length). Water on the glass faces the light leaning toward the frame, the glass normal's lean
            // mirrored, so a drop near the brow lights from above; on flat glass the lit normal comes back exactly.
            float3 GlassNormal(float2 lit, float litZ, VisorGlass glass)
            {
                float3 t = VisorGlassNormal(glass) * float3(-1.0, -1.0, 1.0) + float3(0.0, 0.0, 1.0);
                float3 u = float3(-lit, litZ);
                return t * (dot(t, u) / t.z) - u;
            }

            // VisorRainLookModel.Glint: the lit normal (turned with the glass) toward the scene key light, for a lit slope
            // of length steep, over a bent colour of this luminance (the key's colour is applied by the caller).
            float Glint(float3 litNormal, float steep, float luminance, float3 key)
            {
                float facing = saturate(dot(litNormal, key));
                return pow(facing, _VisorRainGlint.x) * (_VisorRainGlint.y + saturate(luminance * _VisorRainGlint.z))
                    * saturate(steep * VisorGlintSteepGain);
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.uv;
                float4 frame = SAMPLE_TEXTURE2D_LOD(_VisorSource, sampler_LinearClamp, uv, 0);
                // The water rides the helmet's sway: every helmet-space read is at the pixel's place on the helmet at rest,
                // warped onto the curved glass (hUv on flat glass). The frame, the rim and the glass field stay at the
                // screen UV (the live silhouette already sways), and the bend is applied on screen.
                float2 hUv = HelmetUv(VisorRigHelmetUv(uv));
                VisorGlass glass = VisorGlassAt(uv);
                float2 wUv = VisorGlassWarp(glass, hUv);
                float h = Height(wUv);

                // Fine beads: one tile read at the C# mip, only while the bead layer is on (a per-frame value).
                float2 tileSlope = float2(0.0, 0.0);
                float there = 0.0;
                [branch] if (_VisorRainWet.z > 0.5)
                {
                    float3 tile = SAMPLE_TEXTURE2D_LOD(_VisorRainTile, sampler_VisorRainTile, TileUv(wUv), _VisorRainWet.w).rgb;
                    tileSlope = TileSlope(tile.rg);
                    there = There(tile.b, LocalWetness(_VisorRainWet.x, Patch(wUv)), _VisorRainWet.y, h);
                }

                // No water and no bead here: the frame exactly.
                [branch] if (h <= 0.0 && there <= 0.0)
                    return frame;

                // Large drops: the slope of the height, four neighbours one height texel apart, halved. Only where the
                // height here is above 0; elsewhere the normal is 0, so a fine bead alone keeps to six reads.
                float2 n = float2(0.0, 0.0);
                [branch] if (h > 0.0)
                {
                    float2 texel = _VisorRainTexel.xy;
                    float right = Height(wUv + float2(texel.x, 0.0));
                    float left = Height(wUv - float2(texel.x, 0.0));
                    float up = Height(wUv + float2(0.0, texel.y));
                    float down = Height(wUv - float2(0.0, texel.y));
                    n = -float2(right - left, up - down) * 0.5 * _VisorRainLens.y;
                    n *= rsqrt(dot(n, n) + 1.0);
                }

                // A drop bends the view in step with its height, a fine bead by its tile slope; frame heights to UV (x over
                // the aspect), times the helmet's scale on screen and the glass's bend toward the frame.
                float grip = saturate(h / _VisorRainLens.w);
                float2 bend = n * grip + tileSlope * there * _VisorRainLens.z;
                float2 offset = float2(bend.x * _VisorRainLens.x / _VisorAspect, bend.y * _VisorRainLens.x) * _VisorRainHelmet.z
                    * VisorGlassBend(glass);

                // A bent read never shows the helmet: where it would land on the rim, the bend turns round. Both bent reads
                // keep to the frame's texel centres.
                float turn = 1.0 - 2.0 * VisorRimMaskAt(TEXTURE2D_ARGS(_VisorRimMask, sampler_LinearClamp), glass,
                    ClampToTexelCentres(uv - offset));
                float3 bent = SAMPLE_TEXTURE2D_LOD(_VisorSource, sampler_LinearClamp, ClampToTexelCentres(uv - offset * turn), 0).rgb;

                // Light, from the lit slope with its length capped, its normal turned with the glass: the ring
                // (VisorRainLookModel.Ring), in full on the side away from the key; the rim light (RimGain) on the side
                // facing it, brightening what is behind by a share, at least VisorRimFloor; the glint toward the key.
                float2 lit = n * _VisorRainGlint.w + tileSlope * there;
                float litLength = sqrt(dot(lit, lit));
                float steep = min(litLength, VisorSteepCap);
                lit *= steep / max(litLength, 1e-9);
                float3 litNormal = GlassNormal(lit, sqrt(1.0 - steep * steep), glass);
                float3 key = VisorKeyDirection();
                float side = KeySide(litNormal.xy, key);
                float shape = RingShape(steep, there);
                float ring = shape * _VisorRainRing.z * (VisorRingSideFloor + (1.0 - VisorRingSideFloor) * saturate(-side));
                float rimGain = shape * VisorRimLight * saturate(side);
                float3 lighting = (max(bent, VisorRimFloor) * rimGain + Glint(litNormal, steep, dot(bent, VisorLuma), key))
                    * VisorKeyColour();

                // The final mix: as much as the water covers, never on the helmet.
                float water = max(saturate(h * VisorFootprintGain), there);
                float amount = water * (1.0 - VisorRimMaskAt(TEXTURE2D_ARGS(_VisorRimMask, sampler_LinearClamp), glass, uv));
                float keep = 1.0 - ring;
                float3 color = frame.rgb + (bent * keep + lighting - frame.rgb) * amount;
                return float4(color, frame.a);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
