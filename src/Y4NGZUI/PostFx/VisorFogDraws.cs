using System;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace Y4NGZUI
{
    /// <summary>
    /// #1882 (R6-F): the fog stage's eight RTs and the draws of a fog frame: the blur pyramid, the soft rim and the
    /// composite's bindings. Shared by <c>VisorFogStage</c> (which allocates the RTs as RTHandles and draws the composite
    /// through HDRP) and the offline preview (<c>asset-pipeline/UiVisorFogPreview.cs</c>), so the preview draws what the
    /// stage draws. Each draw binds a fixed-size target whole and draws the fullscreen triangle (DrawProcedural, 3
    /// vertices), which is what <c>HDUtils.DrawFullScreen</c> does for an unscaled RTHandle. Needs only UnityEngine;
    /// allocates nothing per frame.
    /// </summary>
    internal static class VisorFogDraws
    {
        internal const int CompositePass = 0; // visor-fog-composite.shader: the composite
        internal const int SpreadPass = 1; // visor-fog-composite.shader: the rim spread
        internal const int DownsamplePass = 0; // visor-downsample.shader has one pass

        // RT slots
        internal const int Half = 0; // ceil(W/2) x ceil(H/2): the frosted blur
        internal const int Quarter = 1; // ceil(W/4) x ceil(H/4): the heavy blur, and the glow's source
        internal const int EighthA = 2; // ceil(W/8) x ceil(H/8): ambient, first pass
        internal const int EighthB = 3; // ceil(W/8) x ceil(H/8): ambient, blurred twice
        internal const int GlowQuarter = 4; // ceil(W/4) x ceil(H/4): bright-pass of the quarter
        internal const int Glow = 5; // ceil(W/8) x ceil(H/8): the glow, blurred once more
        internal const int SoftRim = 6; // SoftRimRows rows: the near rim spread, then the finished soft rim
        internal const int SoftRimCoarse = 7; // SoftRimCoarseRows rows: the far rim spread
        internal const int TargetCount = 8; // RTs of a fog frame: six pyramid levels and two soft rim RTs

        // Draw slots, one property block each
        internal const int SoftRimSlot = 6; // the three soft rim draws use slots 6, 7 and 8
        internal const int SoftRimDraws = 3; // near spread, far spread, blur
        internal const int CompositeSlot = 9; // the last draw's property block
        internal const int DrawsPerFrame = 10; // six pyramid draws, three soft rim draws, the composite

        // Tap spread of each downsample, in source texels
        private const float HalfSpread = 1f; // source -> half
        private const float QuarterSpread = 1.5f; // half -> quarter
        private const float EighthSpread = 2f; // quarter -> eighth A
        private const float AmbientSpread = 2f; // eighth A -> eighth B, the second ambient blur
        private const float GlowQuarterSpread = 1f; // quarter -> glow quarter, with the bright-pass
        private const float GlowSpread = 2f; // glow quarter -> glow
        private const float PlainBlur = -1f; // threshold below 0: no bright-pass

        // Soft rim: the live rim mask spread (each pixel takes its largest distance-weighted tap, so a thin band reaches
        // as far as a thick one) and then blurred. The far spread's weight falls as a logistic, the shape of R6-T's
        // profile (a max filter of 0.06 then a Gaussian of 0.16 frame heights across a thick band), tapered to 0 at its
        // end. On helmet-live-mask.png at 860 x 520, rimNear (SoftRimGain 1.4, no glass edge term) reads 0.88 on the
        // glass touching the top band, 0.56 at 0.1 and 0.27 at 0.2 frame heights below it and falls under 0.05 by 0.34,
        // the same along the whole band (0.87 touching it at 10% from the left). Sizes are rows per frame height
        // (columns follow the aspect, at most an eighth of the frame each way), so the reach is the same at every
        // resolution. Retune the reach with SoftRimFarMiddle and SoftRimFarRate. The bundle builder's GPU self-test runs
        // both spreads (SpreadNear, SpreadFar) against these constants.
        internal const int SoftRimRows = 64; // soft rim rows: one row is 1/64 frame height, 8 px of the 860 x 520 frame
        internal const int SoftRimCoarseRows = 32; // coarse soft rim rows: one row is 1/32 frame height
        internal const float SoftRimNearFull = 1.5f / SoftRimRows; // frame heights the near spread (rim mask -> soft rim, taps one mask texel apart) keeps at full: a 2-texel band then covers 3.5 soft rim rows, so far taps two rows apart never skip it
        internal const float SoftRimNearEnd = 2.5f / SoftRimRows; // frame heights where the near spread reaches 0: a one-row ramp, so the soft rim follows the helmet without stepping
        internal const float SoftRimFarStep = 2f / SoftRimRows; // frame heights between the far spread's taps (soft rim -> coarse): two soft rim rows
        internal const float SoftRimFarMiddle = 0.063f; // frame heights at which the far spread's logistic weight is one half
        internal const float SoftRimFarRate = 10.5f; // steepness of the far spread's logistic weight, per frame height
        internal const float SoftRimFarFull = 0.30f; // frame heights up to which the far spread's logistic is not tapered
        internal const float SoftRimFarEnd = 0.44f; // frame heights where the taper brings the far spread to 0
        private const float SoftRimBlur = 1f / SoftRimCoarseRows; // tap spread of the final blur (coarse -> soft rim), frame heights: one coarse row
        internal const float NoLogistic = 0f; // logistic rate of a spread that is 1 up to its full distance (the near spread)

        /// <summary>The eight RTs' names, by slot.</summary>
        internal static readonly string[] TargetNames =
        {
            "_VisorFogHalf", "_VisorFogQuarter", "_VisorFogEighthA", "_VisorFogEighthB", "_VisorFogGlowQuarter", "_VisorFogGlow",
            "_VisorFogSoftRim", "_VisorFogSoftRimCoarse",
        };

        /// <summary>
        /// The size of RT <paramref name="slot"/> for a <paramref name="width"/> x <paramref name="height"/> source: the
        /// pyramid levels a half, a quarter or an eighth of it (rounded up), the two soft rim RTs sized in rows per frame
        /// height and no larger than an eighth.
        /// </summary>
        internal static void TargetSize(int slot, int width, int height, out int targetWidth, out int targetHeight)
        {
            switch (slot)
            {
                case Half:
                    targetWidth = CeilDiv(width, 2);
                    targetHeight = CeilDiv(height, 2);
                    return;
                case Quarter:
                case GlowQuarter:
                    targetWidth = CeilDiv(width, 4);
                    targetHeight = CeilDiv(height, 4);
                    return;
                case EighthA:
                case EighthB:
                case Glow:
                    targetWidth = CeilDiv(width, 8);
                    targetHeight = CeilDiv(height, 8);
                    return;
                case SoftRim:
                    RowsSize(SoftRimRows, width, height, out targetWidth, out targetHeight);
                    return;
                case SoftRimCoarse:
                    RowsSize(SoftRimCoarseRows, width, height, out targetWidth, out targetHeight);
                    return;
                default:
                    throw new ArgumentOutOfRangeException(nameof(slot));
            }
        }

        /// <summary>True for the two single-channel soft rim RTs, which take <see cref="SoftRimFormat"/>; the pyramid takes the source's format.</summary>
        internal static bool SingleChannel(int slot) => slot == SoftRim || slot == SoftRimCoarse;

        /// <summary>The soft rim RTs' format: R8 where it renders, else R16 float.</summary>
        internal static GraphicsFormat SoftRimFormat() =>
            SystemInfo.IsFormatSupported(GraphicsFormat.R8_UNorm, FormatUsage.Render) ? GraphicsFormat.R8_UNorm : GraphicsFormat.R16_SFloat;

        /// <summary>
        /// Every draw before the composite, in order: the six pyramid levels from <paramref name="source"/>, then with a
        /// rim the soft rim from <paramref name="rimMask"/>, spread near (taps one mask texel apart, so no 2-texel band is
        /// skipped), spread far on the coarse RT and blurred back into the soft rim RT. <paramref name="targets"/> are the
        /// eight RTs sized by <see cref="TargetSize"/>; <paramref name="blocks"/> holds <see cref="DrawsPerFrame"/> blocks.
        /// </summary>
        internal static void DrawLevels(CommandBuffer cmd, Material downsample, Material composite, MaterialPropertyBlock[] blocks,
            Texture source, RenderTexture[] targets, Texture rimMask, float aspect, bool hasRim)
        {
            Downsample(cmd, downsample, blocks[0], source, targets[Half], HalfSpread, PlainBlur);
            Downsample(cmd, downsample, blocks[1], targets[Half], targets[Quarter], QuarterSpread, PlainBlur);
            Downsample(cmd, downsample, blocks[2], targets[Quarter], targets[EighthA], EighthSpread, PlainBlur);
            Downsample(cmd, downsample, blocks[3], targets[EighthA], targets[EighthB], AmbientSpread, PlainBlur);
            Downsample(cmd, downsample, blocks[4], targets[Quarter], targets[GlowQuarter], GlowQuarterSpread, VisorFogModel.GlowThreshold);
            Downsample(cmd, downsample, blocks[5], targets[GlowQuarter], targets[Glow], GlowSpread, PlainBlur);
            if (!hasRim)
                return;

            SpreadNear(cmd, composite, blocks[SoftRimSlot], rimMask, targets[SoftRim], aspect);
            SpreadFar(cmd, composite, blocks[SoftRimSlot + 1], targets[SoftRim], targets[SoftRimCoarse], aspect);
            RenderTexture coarse = targets[SoftRimCoarse];
            Downsample(cmd, downsample, blocks[SoftRimSlot + 2], coarse, targets[SoftRim], SoftRimBlur * coarse.height, PlainBlur);
        }

        /// <summary>
        /// The composite's per-frame bindings into <paramref name="block"/>: the source, the pyramid, the rim mask, the
        /// soft rim (black without a rim), the rain height and the seven vectors of <paramref name="uniforms"/>.
        /// </summary>
        internal static void BindComposite(MaterialPropertyBlock block, Texture source, RenderTexture[] targets, Texture rimMask,
            Texture rainHeight, bool hasRim, in VisorFogUniforms uniforms)
        {
            block.SetTexture(VisorFogUniforms.Ids.Source, source);
            block.SetTexture(VisorFogUniforms.Ids.Half, targets[Half]);
            block.SetTexture(VisorFogUniforms.Ids.Quarter, targets[Quarter]);
            block.SetTexture(VisorFogUniforms.Ids.Ambient, targets[EighthB]);
            block.SetTexture(VisorFogUniforms.Ids.Glow, targets[Glow]);
            block.SetTexture(VisorFogUniforms.Ids.RimMask, rimMask);
            block.SetTexture(VisorFogUniforms.Ids.SoftRim, hasRim ? (Texture)targets[SoftRim] : Texture2D.blackTexture);
            block.SetTexture(VisorFogUniforms.Ids.RainHeight, rainHeight);
            uniforms.Bind(block);
        }

        /// <summary>
        /// One fullscreen draw into a fixed-size target, as <c>HDUtils.DrawFullScreen</c> draws into an unscaled RTHandle
        /// (<c>CoreUtils.SetRenderTarget</c>: mip 0, depth slice -1, no clear, and no viewport, so the target's full size),
        /// then the fullscreen triangle.
        /// </summary>
        internal static void DrawFullScreen(CommandBuffer cmd, Material material, RenderTexture target, MaterialPropertyBlock block, int pass)
        {
            cmd.SetRenderTarget(target, 0, CubemapFace.Unknown, -1);
            cmd.DrawProcedural(Matrix4x4.identity, material, pass, MeshTopology.Triangles, 3, 1, block);
        }

        private static void Downsample(CommandBuffer cmd, Material material, MaterialPropertyBlock block, Texture source,
            RenderTexture target, float spread, float threshold)
        {
            int width = source.width;
            int height = source.height;
            block.SetTexture(VisorFogUniforms.Ids.Source, source);
            block.SetVector(VisorFogUniforms.Ids.SourceTexel, new Vector4(1f / width, 1f / height, width, height));
            block.SetFloat(VisorFogUniforms.Ids.Spread, spread);
            block.SetFloat(VisorFogUniforms.Ids.Threshold, threshold);
            DrawFullScreen(cmd, material, target, block, DownsamplePass);
        }

        /// <summary>The near rim spread: <paramref name="rimMask"/> (one frame height tall) into <paramref name="softRim"/>, taps one mask texel apart.</summary>
        internal static void SpreadNear(CommandBuffer cmd, Material composite, MaterialPropertyBlock block, Texture rimMask,
            RenderTexture softRim, float aspect) =>
            Spread(cmd, composite, block, rimMask, softRim, aspect, 1f / rimMask.height, SoftRimNearFull, SoftRimNearEnd, 0f, NoLogistic);

        /// <summary>The far rim spread: <paramref name="softRim"/> into <paramref name="coarse"/>, taps <see cref="SoftRimFarStep"/> apart under the tapered logistic.</summary>
        internal static void SpreadFar(CommandBuffer cmd, Material composite, MaterialPropertyBlock block, Texture softRim,
            RenderTexture coarse, float aspect) =>
            Spread(cmd, composite, block, softRim, coarse, aspect, SoftRimFarStep, SoftRimFarFull, SoftRimFarEnd, SoftRimFarMiddle,
                SoftRimFarRate);

        /// <summary>
        /// One rim spread (composite pass 1) of <paramref name="source"/> into <paramref name="target"/>: taps
        /// <paramref name="step"/> frame heights apart on a square grid, each counting in full up to
        /// <paramref name="full"/> frame heights and not at all from <paramref name="end"/>, times, for a
        /// <paramref name="rate"/> above 0, a logistic that is one half at <paramref name="middle"/> frame heights.
        /// </summary>
        private static void Spread(CommandBuffer cmd, Material material, MaterialPropertyBlock block, Texture source,
            RenderTexture target, float aspect, float step, float full, float end, float middle, float rate)
        {
            block.SetTexture(VisorFogUniforms.Ids.Source, source);
            block.SetVector(VisorFogUniforms.Ids.SpreadStep, new Vector4(step / aspect, step, step, (float)Math.Ceiling(end / step)));
            block.SetVector(VisorFogUniforms.Ids.SpreadFalloff, new Vector4(full, end, middle, rate));
            DrawFullScreen(cmd, material, target, block, SpreadPass);
        }

        /// <summary>A soft rim RT of <paramref name="rows"/> rows per frame height: no taller or wider than an eighth of the source, columns following its aspect.</summary>
        private static void RowsSize(int rows, int width, int height, out int targetWidth, out int targetHeight)
        {
            targetHeight = Math.Min(rows, CeilDiv(height, 8));
            targetWidth = Math.Min(CeilDiv(width * targetHeight, height), CeilDiv(width, 8));
        }

        private static int CeilDiv(int value, int divisor) => Math.Max(1, (value + divisor - 1) / divisor);
    }
}
