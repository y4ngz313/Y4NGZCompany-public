// The visor's glass and its key light, shared by every visor composite. A composite includes "visor-glass-field.hlsl"
// (relative, beside it) after Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl; this file includes
// nothing and declares only its own names (its texture, its sampler and its globals): the rim mask read takes the
// composite's own mask and sampler as arguments.
// The glass field is a screen-space texture built each frame from the live helmet silhouette (the brow and chin pieces
// that frame the glass) by VisorRimMaskPass.RenderField:
//   r  lip      1 on the frame edge, falling to 0 one lip band inside the glass
//   g  reach    1 at the frame, falling smoothly to 0 at the open centre of the glass
//   ba toFrame  direction from this pixel toward the nearest frame, frame heights (x right, y up), packed * 0.5 + 0.5;
//               unit near the frame, shorter where two frames pull about equally
// Black (all zero) is flat glass: every function below then returns its input or the identity, because each one scales
// toFrame by lip or reach (black decodes toFrame as (-1, -1)).
// The glass curves the same way under the brow and above the chin piece, except that its bend and its warp (the lip bend
// of the Glass shader, VisorGlassWarp and VisorGlassBend) take ChinBendShare of their strength where the frame lies below
// the pixel; toFrame's y decides, so the share runs smoothly from 1 under the brow (toFrame.y >= 0) to ChinBendShare over
// a flat chin top (toFrame.y = -1), and every stage that reads the glass takes the same share.
// The helmet rig (_Y4HelmetRig) is where the helmet sways to on screen against its rest pose: a composite reads anything
// fixed on the helmet (helmet-space textures, bands, patterns) at HelmetUv(VisorRigHelmetUv(uv)), so it rides the sway
// with the frame; the glass field is built from the live silhouette, which already sways, so it stays at the screen uv.
// The globals are set once per frame by VisorGlassState.Apply and _Y4HelmetRig by HelmetRig (CommandBuffer.SetGlobal*,
// Shader.SetGlobal*), never per material, so they are plain globals here and never in a Properties block or a CBUFFER.
// Each function has one return and picks between the flat and the curved result with a select, so the compiler sees
// every value written on every path.
#ifndef VISOR_GLASS_FIELD_INCLUDED
#define VISOR_GLASS_FIELD_INCLUDED

TEXTURE2D(_VisorGlassField);
SAMPLER(sampler_VisorGlassField);
float4 _VisorGlassFieldScale; // xy uv scale of the field target, z Glass Depth (0..2), w frame aspect (width / height)
float4 _VisorGlassFieldTexel; // xy the field texture's size in texels, zw 1 / that size
float4 _VisorGlassShape;      // x mark warp (helmet frame heights), y normal slope over reach, z bend gain, w normal slope over the lip
float4 _VisorGlassEdge;       // x the window along the helmet's edge (frame heights), y its reads (0 = plain reads), z unused, w the margin from the edge past which a read is plain (frame heights)
float4 _VisorKeyLight;        // xyz unit direction toward the light in screen space (x right, y up, z toward the eye, z >= 0.25); w sun weight 0..1
float4 _VisorKeyColor;        // rgb the key light's colour and strength ((1, 1, 1) overhead by day, tinted and brighter in sun); a sun weight
float4 _Y4HelmetRig;          // xy the helmet's sway offset (frame heights, x right, y up), z sin(roll), w cos(roll) - 1 (roll counter-clockwise about the frame centre); all zero at rest

static const float ChinBendShare = 0.5; // the share of the bend and the warp that glass above the chin piece keeps (the brow keeps all)

struct VisorGlass
{
    float lip;      // 1 on the frame edge, 0 one lip band inside
    float reach;    // 1 at the frame, 0 at the open centre
    float2 toFrame; // toward the nearest frame, frame heights (x right, y up)
    float curve;    // the share of the bend and the warp this pixel takes: 1 under the brow, ChinBendShare above the chin piece
};

// The glass at a camera uv (0..1 of the frame, v up; not the helmet uv). The field is read with a cubic B-spline (four
// bilinear reads weighted so they sum the 4 x 4 texels round the uv), so lip, reach and toFrame and their slopes run
// smoothly across the field's texels: a lip bend or a band edge along a slanted frame shows no steps.
VisorGlass VisorGlassAt(float2 uv)
{
    float2 p = uv * _VisorGlassFieldScale.xy * _VisorGlassFieldTexel.xy - 0.5;
    float2 i = floor(p);
    float2 t = p - i;
    float2 t2 = t * t;
    float2 t3 = t2 * t;
    float2 w0 = (1.0 - 3.0 * t + 3.0 * t2 - t3) / 6.0;
    float2 w1 = (4.0 - 6.0 * t2 + 3.0 * t3) / 6.0;
    float2 w2 = (1.0 + 3.0 * t + 3.0 * t2 - 3.0 * t3) / 6.0;
    float2 w3 = t3 / 6.0;
    float2 g0 = w0 + w1;
    float2 g1 = w2 + w3;
    float2 uv0 = (i - 0.5 + w1 / g0) * _VisorGlassFieldTexel.zw;
    float2 uv1 = (i + 1.5 + w3 / g1) * _VisorGlassFieldTexel.zw;
    float4 f = g0.y * (g0.x * SAMPLE_TEXTURE2D_LOD(_VisorGlassField, sampler_VisorGlassField, uv0, 0)
            + g1.x * SAMPLE_TEXTURE2D_LOD(_VisorGlassField, sampler_VisorGlassField, float2(uv1.x, uv0.y), 0))
        + g1.y * (g0.x * SAMPLE_TEXTURE2D_LOD(_VisorGlassField, sampler_VisorGlassField, float2(uv0.x, uv1.y), 0)
            + g1.x * SAMPLE_TEXTURE2D_LOD(_VisorGlassField, sampler_VisorGlassField, uv1, 0));
    VisorGlass g;
    g.lip = f.r;
    g.reach = f.g;
    g.toFrame = f.ba * 2.0 - 1.0;
    g.curve = lerp(1.0, ChinBendShare, saturate(-g.toFrame.y));
    return g;
}

// A screen uv (v up) in the helmet's rest pose: the rig's offset undone, then its roll about the frame centre, in frame
// heights so the roll keeps its shape at any aspect. Exactly screenUv while the rig is at rest (all zero).
float2 VisorRigHelmetUv(float2 screenUv)
{
    float2 toHeights = float2(_VisorGlassFieldScale.w, 1.0);
    float2 d = (screenUv - 0.5) * toHeights - _Y4HelmetRig.xy;
    float2 turn = float2(_Y4HelmetRig.w * d.x + _Y4HelmetRig.z * d.y, _Y4HelmetRig.w * d.y - _Y4HelmetRig.z * d.x);
    return screenUv + (turn - _Y4HelmetRig.xy) / toHeights;
}

// The inverse of VisorRigHelmetUv: where a point of the helmet's rest pose sits on screen once the rig rolls it about the
// frame centre and offsets it. Exactly restUv while the rig is at rest.
float2 VisorRigScreenUv(float2 restUv)
{
    float2 toHeights = float2(_VisorGlassFieldScale.w, 1.0);
    float2 d = (restUv - 0.5) * toHeights;
    float2 turn = float2(_Y4HelmetRig.w * d.x - _Y4HelmetRig.z * d.y, _Y4HelmetRig.w * d.y + _Y4HelmetRig.z * d.x);
    return restUv + (turn + _Y4HelmetRig.xy) / toHeights;
}

// The glass normal in screen space (x right, y up, z toward the eye): it leans away from the frame by
// (slope over reach x reach + slope over the lip x lip); (0, 0, 1) on flat glass.
float3 VisorGlassNormal(VisorGlass g)
{
    float lean = _VisorGlassShape.y * g.reach + _VisorGlassShape.w * g.lip;
    float3 curved = normalize(float3(-g.toFrame * lean, 1.0));
    return lean == 0.0 ? float3(0.0, 0.0, 1.0) : curved;
}

// The rim mask (red, 1 on the helmet) at a screen uv for a pixel with glass g; the composite passes its mask and sampler
// (TEXTURE2D_ARGS(_VisorRimMask, sampler_LinearClamp)). uv may lie off the pixel (a bevel or a bent read): the edge's
// direction is the pixel's toFrame. Outside the lip band, or with the edge reads off, the plain read (1 read). Inside it
// the plain read where a read the margin toward the edge (along -toFrame on the helmet, +toFrame off it) says the same
// (2 reads), else the mean of _VisorGlassEdge.y reads spread over the window along the edge, across toFrame (2 more
// than that), so the half-size mask's raster steps along a slanted edge average into the edge's own line.
float VisorRimMaskAt(TEXTURE2D_PARAM(rimMask, rimSampler), VisorGlass g, float2 uv)
{
    float mask = SAMPLE_TEXTURE2D_LOD(rimMask, rimSampler, uv, 0).r;
    [branch] if (g.lip > 0.0 && _VisorGlassEdge.y > 0.0)
    {
        float2 toFrameUv = float2(g.toFrame.x / _VisorGlassFieldScale.w, g.toFrame.y);
        float2 marginUv = toFrameUv * _VisorGlassEdge.w;
        float past = SAMPLE_TEXTURE2D_LOD(rimMask, rimSampler, mask >= 1.0 ? uv - marginUv : uv + marginUv, 0).r;
        [branch] if (past != mask || (mask > 0.0 && mask < 1.0))
        {
            float2 alongUv = float2(-g.toFrame.y / _VisorGlassFieldScale.w, g.toFrame.x) * _VisorGlassEdge.x;
            int taps = (int)_VisorGlassEdge.y;
            float sum = 0.0;
            [loop] for (int i = 0; i < taps; i++)
                sum += SAMPLE_TEXTURE2D_LOD(rimMask, rimSampler, uv + alongUv * ((i + 0.5) / taps - 0.5), 0).r;
            mask = sum / taps;
        }
    }
    return mask;
}

// The helmet uv to read a glass mark at for the helmet uv hUv of this pixel: read away from the frame by
// warp x 4 reach (1 - reach) x (1 - lip) x curve, so marks squeeze toward the frame where the glass turns away (foreshortening)
// and stretch a little further in. The frame edge (lip near 1) and the open centre (reach 0) read in place, so a mark
// on the frame edge stays there rather than under the helmet; hUv itself on flat glass.
float2 VisorGlassWarp(VisorGlass g, float2 hUv)
{
    float pull = _VisorGlassShape.x * 4.0 * g.reach * (1.0 - g.reach) * (1.0 - g.lip) * g.curve;
    float2 warped = hUv - g.toFrame * pull * float2(1.0 / _VisorGlassFieldScale.w, 1.0);
    return pull == 0.0 ? hUv : warped;
}

// The refraction multiplier: 1 + bend gain x reach^2 x curve, rising toward the frame; exactly 1 when flat.
float VisorGlassBend(VisorGlass g)
{
    return 1.0 + _VisorGlassShape.z * g.reach * g.reach * g.curve;
}

// The key light's unit direction in screen space (x right, y up, z toward the eye).
float3 VisorKeyDirection()
{
    return _VisorKeyLight.xyz;
}

// The key light's colour and strength: (1, 1, 1) overhead by day, tinted and brighter in sun, dimmer in the dark.
float3 VisorKeyColour()
{
    return _VisorKeyColor.rgb;
}

#endif // VISOR_GLASS_FIELD_INCLUDED
