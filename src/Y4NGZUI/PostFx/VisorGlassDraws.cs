using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Y4NGZUI
{
    /// <summary>
    /// The visor glass's strengths, sizes and shapes, its two chains and its two shaders' bindings. The field chain turns
    /// the helmet's rim mask into the glass field every visor composite reads through <c>visor-glass-field.hlsl</c>: two
    /// blurred levels of the mask and one draw of <c>Hidden/Y4NGZ/Visor/GlassField</c> that gathers them into the lip, the
    /// reach and the direction toward the frame (<see cref="DrawField"/>, for <c>VisorRimMaskPass</c>). The glare chain is
    /// the bright-pass of the frame, a streak level smeared along the rows and two veil levels each softened by a
    /// same-size pass (<see cref="DrawBright"/>, for <c>VisorGlassStage</c>). The composite <c>Hidden/Y4NGZ/Visor/Glass</c>
    /// takes <see cref="BindComposite"/>. Each chain draw binds a fixed-size target whole and draws the fullscreen triangle
    /// (DrawProcedural, 3 vertices), which is what <c>HDUtils.DrawFullScreen</c> does for an unscaled RTHandle. Every size
    /// is a share of the frame's height, so the glass looks the same at every resolution. The field's shape, the reads
    /// along the helmet's edge and the key light are globals <c>VisorGlassState.Apply</c> sets (<see cref="GlassShape"/>,
    /// <see cref="EdgeReads"/>). Needs only UnityEngine; allocates nothing per frame.
    /// </summary>
    internal static class VisorGlassDraws
    {
        internal const int CompositePass = 0; // visor-glass.shader: VisorGlass
        internal const int FieldPass = 0; // visor-glass-field.shader: VisorGlassField

        // Glare chain slots, each in the source's format. The quarter follows the frame, so the bright-pass sees every
        // bright spot; the levels after it have a fixed number of rows, so the streak and the veil cover the same share
        // of the screen at every resolution. The composite gates all glare on the veil, so the wide level reaches past the
        // streak's farthest tap and the glare fades to nothing before the gate; the same-size passes blur each veil level
        // by about one of its own texels, so its bilinear reads have no steps.
        internal const int Quarter = 0; // ceil(W/4) x ceil(H/4): the bright-pass
        internal const int Fine = 1; // FineRows high: the bright-pass at the streak's height
        internal const int StreakSmear = 2; // FineRows high, StreakSmearStretch times wider texels: blurred along the rows
        internal const int Streak = 3; // FineRows high, StreakStretch times wider texels: the streak's light (_VisorGlareStreak)
        internal const int VeilBlur = 4; // VeilRows high
        internal const int Veil = 5; // VeilRows high, softened: the veil (_VisorGlareVeil)
        internal const int WideBlur = 6; // WideBlurRows high
        internal const int WideCoarse = 7; // WideRows high
        internal const int Wide = 8; // WideRows high, softened: the veil's wide share (_VisorGlareWide)
        internal const int GlareTargetCount = 9;

        // Field chain slots: the mask's blurred levels, single channel like the mask, then the field itself (RGBA8).
        internal const int FieldCapture = 0; // a quarter of the mask each way (an eighth of the frame)
        internal const int FieldNarrow = 1; // NarrowRows high: the coarse level's source
        internal const int FieldCoarse = 2; // CoarseRows high: the reach's level
        internal const int Field = 3; // NarrowRows high, RGBA8: the glass field (_VisorGlassField)
        internal const int FieldLip = 4; // NarrowRows high: the narrow level softened, the lip's level
        internal const int FieldTargetCount = 5;

        private const int FineRows = 135;
        private const float StreakSmearStretch = 2.5f; // the smear level's texels are this many times as wide as high
        private const float StreakStretch = 6f; // the streak level's texels are this many times as wide as high: bilinear reads join the streak's taps into one line
        private const int VeilRows = 68;
        private const int WideBlurRows = 34;
        private const int WideRows = 17;
        private const int NarrowRows = 72; // the narrow levels and the field: about 0.014 frame heights a texel
        private const int CoarseRows = 16; // the reach's level: about 0.06 frame heights a texel

        // The glass field, at every Glass Depth above 0 (Glass Depth scales what the composites do with it)
        internal const float LipHeights = 0.15f; // the lip band: lip falls from 1 on the frame to 0 this far in, frame heights
        internal const float ReachHeights = 0.4f; // reach falls from 1 at the frame to 0 this far in, frame heights
        private const int LipTaps = 7; // the lip's gather: taps to each side (a 15 x 15 grid, the disk read), about one and a half narrow texels apart
        private const int ReachTaps = 8; // the reach's gather: taps to each side, under one coarse texel apart, so they sum the soft coarse level smoothly
        private const float ToFrameFloor = 0.02f; // a summed frame pull (0.15 per straight frame edge at its edge) shorter than this shortens toFrame, so it passes smoothly through 0 where the brow and the chin pull equally
        // Maths, not a look: the steepest slope of lip or reach on a straight edge, times its radius: 2 x 16 / (5 pi) for
        // saturate(2 x coverage) under the kernel (1 - r^2 / R^2)^2.
        private const float FieldEdgeSlope = 32f / (5f * (float)Math.PI);
        private const float FoldShare = 0.85f; // a lip bend or a mark warp is never steeper than this share of folding the view over

        // The glass's shape (_VisorGlassShape), each per unit of Glass Depth
        internal const float WarpHeights = 0.02f; // marks squeeze toward the frame: read up to 4 reach (1 - reach) x this further from it, frame heights; above the chin piece the shader keeps ChinBendShare of it
        internal const float NormalSlopePerDepth = 0.35f; // the glass normal leans away from the frame by this x reach
        internal const float LipSlopePerDepth = 0.6f; // and by this x lip
        internal const float BendPerDepth = 0.8f; // refraction multiplier 1 + this x reach^2 (above the chin piece, x ChinBendShare)
        private const float WarpFoldHeights = FoldShare * ReachHeights / (4f * FieldEdgeSlope); // the warp's cap, frame heights: about 0.0417

        // The lip and the tint, at a setting of 1 (the settings run 0..2)
        internal const float LipRefractHeights = 0.06f; // lip bend: the view on the frame is read from this far in, frame heights, times Rim Bend x Glass Depth, held under LipFoldHeights (reached at about 1); above the chin piece the shader keeps ChinBendShare of the shift (visor-glass-field.hlsl)
        internal const float DispersionShare = 0.06f; // lip bend: red is shifted this share further and blue this share less than green
        private const float LipFoldHeights = FoldShare * LipHeights / (FieldEdgeSlope * (1f + DispersionShare)); // the lip bend's cap, frame heights: about 0.059
        internal const float LipDarkShare = 0.25f; // the lip darkens the view on the frame by this share, falling to 0 one lip band in, times Glass Depth (at most all)
        internal const float TintDarken = 0.3f; // over the lip the glass darkens the view by up to this share of its luma at the frame, times Glass Depth
        private static readonly Vector3 TintCool = new Vector3(0.8f, 0.9f, 1f); // the tint's hue: cool

        // The bevel line along the frame, at a setting of 1
        internal const float BevelHeights = 0.005f; // its width, frame heights
        private const float BevelMinPixels = 1.5f; // never thinner than this many pixels, nor is the dark line
        // Its light: the scene's light well inside the glass plus the glare's veil, eased under BevelLightCeiling, times
        // this, times Rim Sheen x Glass Depth: about nine times the light it catches in a dim room, and black with none
        internal const float BevelGain = 9f;
        private const float BevelLightCeiling = 0.1f; // the light it catches eases toward this luma: light / (1 + luma / this), so a sunlit edge stays a line
        private const float BevelFacingFloor = 0.5f; // share of its light where it faces away from the key light, so the whole contour reads
        private const float BevelFacingPower = 2f; // how tightly it brightens where its normal faces the key light's half vector
        private const float BevelTilt = 1f; // its normal leans away from the frame by this per unit toward the eye (45 degrees)
        internal const float BevelDarkShare = 0.4f; // the dark line just inside it darkens the view by this share, times Glass Depth (at most all)
        private const float BevelDarkHeights = 0.005f; // the dark line's width past the bright line, frame heights

        // The rim mask read along the helmet's edge inside the lip band (_VisorGlassEdge, a global every composite reads
        // through VisorRimMaskAt), in the mask's own texels: on an edge sloping 1 in n its raster steps are one texel high
        // and n long, and a plain read would show them
        private const float EdgeWindowTexels = 16f; // the window along the edge: steps on a slope of 1 in 16 or steeper average into the edge's line
        private const int EdgeTaps = 8; // reads over the window, two texels apart; 0 reads the mask plainly
        private const float EdgeMarginTexels = 3f; // farther than this from the edge (a texel of steps plus the window's lean and curve) one plain read is exact

        // The scene light the bevel catches: the light that reaches the glass, read well inside it, past the dark frame
        // and the dark ceiling or floor beside it
        private const float ScenePullHeights = 0.25f; // the scene taps sit this far in from the frame at reach 1, frame heights
        private const float SceneTapHeights = 0.12f; // the four taps' diagonal spread, frame heights

        // The sheen, at a setting of 1
        internal const float SheenGain = 0.6f; // the band's light: the key colour x the view's luma x this, times Rim Sheen x Glass Depth
        // Outdoors by day the sheen is this share of SheenGain, eased by VisorGlassState.Daylight: the key light is stronger
        // there and the sky behind the glass is brighter
        internal const float SheenDaylightShare = 0.5f;
        internal const float SheenHalfWidthHeights = 0.16f; // the band's half width, helmet frame heights
        private const float SheenSlideHeights = 0.5f; // the band moves this far along its axis per unit of the key light's screen direction, helmet frame heights
        private const float SheenRestHeights = 0.1f; // the band's centre line sits this far from the helmet's centre along its axis with the key light straight ahead
        private static readonly Vector2 SheenAxis = new Vector2(0.5f, 0.8660254f); // the band's unit normal: it runs from lower right to upper left
        // Outside the lip band the sheen and the wear it lights add at most this many display levels (of 255) to the
        // pixel they light, so the open glass stays clear; inside the band lip frees them
        internal const float SheenCapLevels = 2f;

        // The wear map, at a Glass Wear of 1, whatever the Glass Depth: invisible in flat light
        private const float WearVeilGain = 6f; // lit by the glare's veil (after the glare's ceiling) x this
        private const float WearSheenGain = 1f; // lit by the sheen x this: faint, and held to the sheen cap outside the lip band
        private const float GrimeReachShare = 0.5f; // grime gathers by max(lip, this x reach)
        private static readonly Vector4 WearWeights = new Vector4(1f, 2f, 1f, 0.5f); // smudges, scratches, dust, grime

        // The glare, at a Glare of 1
        internal const float VeilGain = 0.9f; // glare veil
        internal const float StreakGain = 0.6f; // glare streak
        internal const float WetGlareGain = 0.8f; // glare on wet glass: times 1 + this x saturate(rain height x WetHeightGain)
        // Linear scene luma that starts to glare, times Glare Threshold (the frame's 1 is display white): above lit walls
        // and the bulk of an overcast sky, below lamps. A frame with much bright surface is held down by the glare budget
        // (VisorGlareBudget), not by this.
        internal const float GlareThresholdBase = 0.3f;
        private const float GlareCeiling = 1f; // the glare's luma eases toward this: light / (1 + luma / ceiling)
        private const float StreakSpacingHeights = 0.04f; // streak tap spacing, frame heights of the helmet: the streak reaches three of these
        private const float ReachGlareGain = 0.5f; // glare toward the frame: times 1 + this x Glass Depth x reach^2
        private const float StreakBowPerDepth = 1.2f; // the streak's arc rises this x Glass Depth per squared frame height of reach at the top or bottom edge
        private const float VeilShare = 0.6f; // the veil level's share of the veil
        private const float WideShare = 0.4f; // the wide level's share of the veil
        private const float VeilFloor = 1e-4f; // a veil whose largest channel is under this is no glare
        private const float WetHeightGain = 4f; // rain height to wet share: saturate(height x this)
        private static readonly Vector4 StreakWeights = new Vector4(0.25f, 0.15f, 0.10f, 0f); // tap pairs 1, 2 and 3 out; both sides sum to 1

        // Tap spread of each chain draw, in source texels: at least this, and at least half the rows (or, along the rows,
        // the columns) the draw folds into one, so the nine taps cover every source texel.
        private const float QuarterSpread = 2f; // source -> quarter: taps two texels apart, each a 2 x 2 average, cover the 4 x 4 cell and a texel round it
        private const float FineSpread = 1f; // quarter -> fine level
        private const float StreakSpread = 1f; // fine -> smear -> streak level, along the rows only
        private const float VeilSpread = 1.5f; // fine -> veil level: wider, so the veil stays soft
        private const float WideSpread = 2f; // veil -> wide blur -> wide level
        private const float SoftSpread = 1.5f; // a level into one of its own size
        private const float FieldCaptureSpread = 2f; // mask -> capture
        private const float FieldNarrowSpread = 1f; // capture -> narrow level
        // narrow -> the lip's level, same size: taps two texels apart, so the level's edge ramps over about two of the lip's
        // tap spacings and the lip's gather sums it smoothly (no step where a row of taps crosses the frame's edge)
        private const float FieldLipSpread = 2f;
        private const float FieldCoarseSpread = 2f; // narrow -> coarse level: wider, so the reach falls off smoothly
        private const float PlainBlur = -1f; // threshold below 0: no bright-pass

        /// <summary>The glare chain RTs' names, by slot.</summary>
        internal static readonly string[] GlareTargetNames =
        {
            "_VisorGlareQuarter", "_VisorGlareFine", "_VisorGlareStreakSmear", "_VisorGlareStreak", "_VisorGlareVeilBlur",
            "_VisorGlareVeil", "_VisorGlareWideBlur", "_VisorGlareWideCoarse", "_VisorGlareWide",
        };

        /// <summary>The field chain RTs' names, by slot.</summary>
        internal static readonly string[] FieldTargetNames =
        {
            "_VisorGlassFieldCapture", "_VisorGlassFieldNarrow", "_VisorGlassFieldCoarse", "_VisorGlassField", "_VisorGlassFieldLip",
        };

        // The same every frame.
        private static readonly Vector4 LipKernel = new Vector4(LipHeights, LipHeights / LipTaps, LipTaps, 0f);
        private static readonly Vector4 ReachKernel = new Vector4(ReachHeights, ReachHeights / ReachTaps, ReachTaps, 0f);
        private static readonly Vector4 Scene = new Vector4(ScenePullHeights, SceneTapHeights, BevelLightCeiling, 0f);
        private static readonly Vector4 SheenAxisVector = new Vector4(SheenAxis.x, SheenAxis.y, 0f, 0f);
        private static readonly Vector4 Cap = new Vector4(SheenCapLevels / 255f, 0f, 0f, 0f);
        // The wear's lights: the glare's veil and the sheen.
        private static readonly Vector4 WearLight = new Vector4(WearVeilGain, WearSheenGain, 0f, 0f);
        private static readonly Vector4 GlareMix = new Vector4(VeilShare, WideShare, VeilFloor, WetHeightGain);
        // The tint at the frame for Glass Depth 1: TintCool scaled to a luma of 1 - TintDarken.
        private static readonly Vector3 TintAtDepth1 = TintCool * ((1f - TintDarken) / (0.2126f * TintCool.x + 0.7152f * TintCool.y + 0.0722f * TintCool.z));

        // visor-downsample.shader, visor-glass-field.shader and visor-glass.shader
        private static readonly int SourceId = Shader.PropertyToID("_VisorSource");
        private static readonly int SourceTexelId = Shader.PropertyToID("_VisorSourceTexel");
        private static readonly int SpreadId = Shader.PropertyToID("_VisorSpread");
        private static readonly int ThresholdId = Shader.PropertyToID("_VisorThreshold");
        private static readonly int FieldNarrowId = Shader.PropertyToID("_VisorFieldNarrow");
        private static readonly int FieldCoarseId = Shader.PropertyToID("_VisorFieldCoarse");
        private static readonly int FieldLipId = Shader.PropertyToID("_VisorFieldLip");
        private static readonly int FieldReachId = Shader.PropertyToID("_VisorFieldReach");
        private static readonly int FieldFrameId = Shader.PropertyToID("_VisorFieldFrame");
        private static readonly int SourceScaleId = Shader.PropertyToID("_VisorSourceScale");
        private static readonly int RimMaskId = Shader.PropertyToID("_VisorRimMask");
        private static readonly int RainHeightId = Shader.PropertyToID("_VisorRainHeight");
        private static readonly int WearMapId = Shader.PropertyToID("_VisorGlassWear");
        private static readonly int HelmetId = Shader.PropertyToID("_VisorGlassHelmet");
        private static readonly int LipId = Shader.PropertyToID("_VisorGlassLip");
        private static readonly int BevelId = Shader.PropertyToID("_VisorGlassBevel");
        private static readonly int TintId = Shader.PropertyToID("_VisorGlassTint");
        private static readonly int SceneId = Shader.PropertyToID("_VisorGlassScene");
        private static readonly int SheenId = Shader.PropertyToID("_VisorGlassSheen");
        private static readonly int SheenAxisId = Shader.PropertyToID("_VisorGlassSheenAxis");
        private static readonly int CapId = Shader.PropertyToID("_VisorGlassCap");
        private static readonly int BevelDarkId = Shader.PropertyToID("_VisorGlassBevelDark");
        private static readonly int GlareId = Shader.PropertyToID("_VisorGlare");
        private static readonly int GlareShapeId = Shader.PropertyToID("_VisorGlareShape");
        private static readonly int GlareMixId = Shader.PropertyToID("_VisorGlareMix");
        private static readonly int StreakWeightsId = Shader.PropertyToID("_VisorGlareStreakWeights");
        private static readonly int GlareStreakId = Shader.PropertyToID("_VisorGlareStreak");
        private static readonly int GlareVeilId = Shader.PropertyToID("_VisorGlareVeil");
        private static readonly int GlareWideId = Shader.PropertyToID("_VisorGlareWide");
        private static readonly int WearId = Shader.PropertyToID("_VisorWear");
        private static readonly int WearWeightsId = Shader.PropertyToID("_VisorWearWeights");
        private static readonly int WearLightId = Shader.PropertyToID("_VisorWearLight");

        /// <summary>The size of glare chain RT <paramref name="slot"/> for a <paramref name="width"/> x <paramref name="height"/> source.</summary>
        internal static void GlareSize(int slot, int width, int height, out int targetWidth, out int targetHeight)
        {
            switch (slot)
            {
                case Quarter:
                    targetWidth = CeilDiv(width, 4);
                    targetHeight = CeilDiv(height, 4);
                    return;
                case Fine:
                    RowsSize(FineRows, 1f, width, height, out targetWidth, out targetHeight);
                    return;
                case StreakSmear:
                    RowsSize(FineRows, StreakSmearStretch, width, height, out targetWidth, out targetHeight);
                    return;
                case Streak:
                    RowsSize(FineRows, StreakStretch, width, height, out targetWidth, out targetHeight);
                    return;
                case VeilBlur:
                case Veil:
                    RowsSize(VeilRows, 1f, width, height, out targetWidth, out targetHeight);
                    return;
                case WideBlur:
                    RowsSize(WideBlurRows, 1f, width, height, out targetWidth, out targetHeight);
                    return;
                case WideCoarse:
                case Wide:
                    RowsSize(WideRows, 1f, width, height, out targetWidth, out targetHeight);
                    return;
                default:
                    throw new ArgumentOutOfRangeException(nameof(slot));
            }
        }

        /// <summary>The size of field chain RT <paramref name="slot"/> for a <paramref name="maskWidth"/> x <paramref name="maskHeight"/> rim mask.</summary>
        internal static void FieldSize(int slot, int maskWidth, int maskHeight, out int targetWidth, out int targetHeight)
        {
            switch (slot)
            {
                case FieldCapture:
                    targetWidth = CeilDiv(maskWidth, 4);
                    targetHeight = CeilDiv(maskHeight, 4);
                    return;
                case FieldNarrow:
                case Field:
                case FieldLip:
                    RowsSize(NarrowRows, 1f, maskWidth, maskHeight, out targetWidth, out targetHeight);
                    return;
                case FieldCoarse:
                    RowsSize(CoarseRows, 1f, maskWidth, maskHeight, out targetWidth, out targetHeight);
                    return;
                default:
                    throw new ArgumentOutOfRangeException(nameof(slot));
            }
        }

        /// <summary>The scene luma that starts to glare for a Glare Threshold of <paramref name="setting"/> (0 when not above 0).</summary>
        internal static float Threshold(float setting) => GlareThresholdBase * Positive(setting);

        /// <summary>
        /// <c>_VisorGlassShape</c> for Glass Depth <paramref name="depth"/> (0 when not above 0, NaN included) and the
        /// helmet's on-screen <paramref name="helmetScale"/> (sanitised by the caller): (mark warp in helmet frame heights,
        /// normal slope over reach, bend gain, normal slope over the lip), each 0 at depth 0. The warp is held under
        /// folding the marks over on screen.
        /// </summary>
        internal static Vector4 GlassShape(float depth, float helmetScale)
        {
            depth = Positive(depth);
            float warp = Math.Min(WarpHeights * depth, WarpFoldHeights) / (helmetScale > 0f ? helmetScale : 1f);
            return new Vector4(warp, NormalSlopePerDepth * depth, BendPerDepth * depth, LipSlopePerDepth * depth);
        }

        /// <summary>
        /// <c>_VisorGlassEdge</c> for a rim mask <paramref name="maskHeight"/> texels high (1 when not above 1): (the window
        /// along the helmet's edge, its reads, 0, the margin past which a read is plain), sizes in frame heights.
        /// </summary>
        internal static Vector4 EdgeReads(int maskHeight)
        {
            float texel = 1f / Math.Max(1, maskHeight);
            return new Vector4(EdgeWindowTexels * texel, EdgeTaps, 0f, EdgeMarginTexels * texel);
        }

        /// <summary>
        /// The field chain from <paramref name="rimMask"/> (the helmet's rim mask, red 1 on the helmet) into the five
        /// <paramref name="targets"/> sized by <see cref="FieldSize"/>: four plain blurs of <paramref name="downsample"/>
        /// (<c>Hidden/Y4NGZ/Visor/Downsample</c>) pass <paramref name="downsamplePass"/> into the capture, the narrow level,
        /// the lip's level (the narrow level softened in place) and the coarse level, then one draw of
        /// <paramref name="field"/> (<c>Hidden/Y4NGZ/Visor/GlassField</c>) pass <paramref name="fieldPass"/> into the field,
        /// for a frame of <paramref name="aspect"/>. The draws share <paramref name="block"/>; the command buffer copies its
        /// values at each draw.
        /// </summary>
        internal static void DrawField(CommandBuffer cmd, Material downsample, int downsamplePass, Material field, int fieldPass,
            Texture rimMask, RenderTexture[] targets, float aspect, MaterialPropertyBlock block)
        {
            Downsample(cmd, downsample, downsamplePass, block, rimMask, targets[FieldCapture], FieldCaptureSpread, PlainBlur);
            Downsample(cmd, downsample, downsamplePass, block, targets[FieldCapture], targets[FieldNarrow], FieldNarrowSpread, PlainBlur);
            Downsample(cmd, downsample, downsamplePass, block, targets[FieldNarrow], targets[FieldLip], FieldLipSpread, PlainBlur);
            Downsample(cmd, downsample, downsamplePass, block, targets[FieldNarrow], targets[FieldCoarse], FieldCoarseSpread, PlainBlur);
            block.SetTexture(FieldNarrowId, targets[FieldLip]);
            block.SetTexture(FieldCoarseId, targets[FieldCoarse]);
            block.SetVector(FieldLipId, LipKernel);
            block.SetVector(FieldReachId, ReachKernel);
            block.SetVector(FieldFrameId, new Vector4(aspect, ToFrameFloor, 0f, 0f));
            Draw(cmd, field, fieldPass, block, targets[Field]);
        }

        /// <summary>
        /// The glare chain from <paramref name="source"/> (a fixed-size frame, UV scale 1) into the nine
        /// <paramref name="targets"/> sized by <see cref="GlareSize"/>: the quarter with the bright-pass at
        /// <paramref name="threshold"/> (<see cref="Threshold"/>; an ordinary scene stays black), then plain blurs: the fine
        /// level, the streak smeared along the rows in two draws, and the veil and wide levels, each softened by a draw into
        /// its own size. Each is one draw of <paramref name="downsample"/> (<c>Hidden/Y4NGZ/Visor/Downsample</c>) pass
        /// <paramref name="downsamplePass"/>; the draws share <paramref name="block"/>; the command buffer copies its values
        /// at each draw.
        /// </summary>
        internal static void DrawBright(CommandBuffer cmd, Material downsample, int downsamplePass, Texture source,
            RenderTexture[] targets, float threshold, MaterialPropertyBlock block)
        {
            Downsample(cmd, downsample, downsamplePass, block, source, targets[Quarter], QuarterSpread, threshold);
            Downsample(cmd, downsample, downsamplePass, block, targets[Quarter], targets[Fine], FineSpread, PlainBlur);
            Downsample(cmd, downsample, downsamplePass, block, targets[Fine], targets[StreakSmear], StreakSpread, PlainBlur, true);
            Downsample(cmd, downsample, downsamplePass, block, targets[StreakSmear], targets[Streak], StreakSpread, PlainBlur, true);
            Downsample(cmd, downsample, downsamplePass, block, targets[Fine], targets[VeilBlur], VeilSpread, PlainBlur);
            Downsample(cmd, downsample, downsamplePass, block, targets[VeilBlur], targets[Veil], SoftSpread, PlainBlur);
            Downsample(cmd, downsample, downsamplePass, block, targets[Veil], targets[WideBlur], WideSpread, PlainBlur);
            Downsample(cmd, downsample, downsamplePass, block, targets[WideBlur], targets[WideCoarse], WideSpread, PlainBlur);
            Downsample(cmd, downsample, downsamplePass, block, targets[WideCoarse], targets[Wide], SoftSpread, PlainBlur);
        }

        /// <summary>
        /// The composite's bindings into <paramref name="block"/>: the source with its UV scale and texel, the rim mask, the
        /// rain height, the glare chain's streak, veil and wide levels (any texture while the glare is 0: the shader reads
        /// none of them), the wear map (null for none) and the helmet at rest (offset u, offset v, scale, aspect; sanitised
        /// by the caller; the shader adds the rig's sway), then every strength from the settings, each read as 0
        /// when not above 0 (NaN included): <paramref name="depth"/> scales the lip, the tint, the bevel and its dark line
        /// and the sheen (all off at 0); <paramref name="rimBend"/> the lip bend (its shift on the frame held
        /// under <see cref="LipFoldHeights"/>); <paramref name="rimSheen"/> the bevel and the sheen; <paramref name="glare"/>
        /// the glare (its wet gain only while <paramref name="wetness"/> is above 0); <paramref name="glassWear"/> the wear,
        /// whatever the depth. <paramref name="daylight"/> (<see cref="VisorGlassState.Daylight"/>, 0..1, NaN as 0) eases
        /// the sheen to <see cref="SheenDaylightShare"/>.
        /// </summary>
        internal static void BindComposite(MaterialPropertyBlock block, Texture source, Vector2 sourceScale, Texture rimMask,
            Texture rainHeight, Texture streak, Texture veil, Texture wide, Texture wear, Vector4 helmet, float depth,
            float rimBend, float rimSheen, float glare, float wetness, float glassWear, float daylight)
        {
            float width = Math.Max(1, source.width);
            float height = Math.Max(1, source.height);
            depth = Positive(depth);
            glare = Positive(glare);
            float rim = Positive(rimSheen) * depth;
            float day = Math.Min(1f, Positive(daylight));
            float wearGain = wear != null ? Positive(glassWear) : 0f;
            // The wear map spans the helmet each way whatever its own aspect: its mip follows the axis with more texels per pixel.
            float helmetScale = helmet.z > 0f ? helmet.z : 1f;
            float wearMip = wear != null
                ? Math.Max(0f, (float)Math.Log(Math.Max(wear.width / (width * helmetScale), wear.height / (height * helmetScale)), 2d))
                : 0f;

            block.SetTexture(SourceId, source);
            block.SetVector(SourceScaleId, new Vector4(sourceScale.x, sourceScale.y, 0f, 0f));
            block.SetVector(SourceTexelId, new Vector4(1f / width, 1f / height, width, height));
            block.SetTexture(RimMaskId, rimMask);
            block.SetTexture(RainHeightId, rainHeight);
            block.SetTexture(GlareStreakId, streak);
            block.SetTexture(GlareVeilId, veil);
            block.SetTexture(GlareWideId, wide);
            block.SetTexture(WearMapId, wear != null ? wear : Texture2D.blackTexture);
            block.SetVector(HelmetId, helmet);

            float bevelFloor = BevelMinPixels / height;
            float lipShift = Math.Min(LipRefractHeights * Positive(rimBend) * depth, LipFoldHeights);
            block.SetVector(LipId, new Vector4(lipShift, DispersionShare, Math.Min(1f, LipDarkShare * depth),
                Math.Max(BevelHeights, bevelFloor)));
            block.SetVector(BevelId, new Vector4(BevelGain * rim, BevelFacingFloor, BevelFacingPower, BevelTilt));
            block.SetVector(BevelDarkId, new Vector4(Math.Min(1f, BevelDarkShare * depth), Math.Max(BevelDarkHeights, bevelFloor), 0f, 0f));
            block.SetVector(TintId, new Vector4(Transmission(TintAtDepth1.x, depth), Transmission(TintAtDepth1.y, depth),
                Transmission(TintAtDepth1.z, depth), 0f));
            block.SetVector(SceneId, Scene);
            block.SetVector(SheenId, new Vector4(SheenGain * rim * (1f + (SheenDaylightShare - 1f) * day), SheenHalfWidthHeights,
                SheenSlideHeights, SheenRestHeights));
            block.SetVector(SheenAxisId, SheenAxisVector);
            block.SetVector(CapId, Cap);

            block.SetVector(GlareId, new Vector4(VeilGain * glare, StreakGain * glare, glare > 0f && wetness > 0f ? WetGlareGain : 0f, 0f));
            block.SetVector(GlareShapeId, new Vector4(GlareCeiling, StreakSpacingHeights, ReachGlareGain * depth, StreakBowPerDepth * depth));
            block.SetVector(GlareMixId, GlareMix);
            block.SetVector(StreakWeightsId, StreakWeights);

            block.SetVector(WearId, new Vector4(wearGain, wearMip, GrimeReachShare, 0f));
            block.SetVector(WearWeightsId, WearWeights);
            block.SetVector(WearLightId, WearLight);
        }

        // The tint's transmission of one channel at Glass Depth depth: 1 - depth x (1 - its transmission at depth 1), never below 0.
        private static float Transmission(float atDepth1, float depth) => Math.Max(0f, 1f - depth * (1f - atDepth1));

        // alongRows: the taps' vertical offset is 0 (_VisorSourceTexel.y bound to 0), so the draw blurs across the rows only
        // and its spread follows the columns it folds into one.
        private static void Downsample(CommandBuffer cmd, Material material, int pass, MaterialPropertyBlock block, Texture source,
            RenderTexture target, float minSpread, float threshold, bool alongRows = false)
        {
            int width = source.width;
            int height = source.height;
            float fold = alongRows ? (float)width / Math.Max(1, target.width) : (float)height / Math.Max(1, target.height);
            block.SetTexture(SourceId, source);
            block.SetVector(SourceTexelId, new Vector4(1f / width, alongRows ? 0f : 1f / height, width, height));
            block.SetFloat(SpreadId, Math.Max(minSpread, 0.5f * fold));
            block.SetFloat(ThresholdId, threshold);
            Draw(cmd, material, pass, block, target);
        }

        // HDUtils.DrawFullScreen into an unscaled RTHandle: mip 0, depth slice -1, no clear, the target's full size.
        private static void Draw(CommandBuffer cmd, Material material, int pass, MaterialPropertyBlock block, RenderTexture target)
        {
            cmd.SetRenderTarget(target, 0, CubemapFace.Unknown, -1);
            cmd.DrawProcedural(Matrix4x4.identity, material, pass, MeshTopology.Triangles, 3, 1, block);
        }

        // rows high and as wide as the frame's aspect asks, divided by stretch (each texel stretch times as wide as high), rounded up.
        private static void RowsSize(int rows, float stretch, int width, int height, out int targetWidth, out int targetHeight)
        {
            targetHeight = rows;
            targetWidth = Math.Max(1, (int)Math.Ceiling((double)rows * width / (Math.Max(1, height) * (double)stretch)));
        }

        private static float Positive(float value) => value > 0f ? value : 0f;

        private static int CeilDiv(int value, int divisor) => Math.Max(1, (value + divisor - 1) / divisor);
    }
}
