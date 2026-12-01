using System;
using UnityEngine;

namespace Y4NGZUI
{
    /// <summary>
    /// #1882 (R6-R): the uniforms of the four rain shaders (<c>visor-rain-height</c>, <c>visor-blur</c>, <c>visor-levels</c>,
    /// <c>visor-rain-composite</c>), every number taken from a <see cref="VisorRainLookModel"/> constant. Once per material
    /// the fixed values (<see cref="SetBlurConstants"/>, <see cref="SetLevelsConstants"/>, <see cref="SetCompositeConstants"/>);
    /// per draw the height, blur and levels blocks (<see cref="SetHeight"/>, <see cref="SetBlur"/>, <see cref="SetLevels"/>);
    /// per frame the composite's, from one <see cref="VisorRainLookModel.Uniforms"/> value (<see cref="Pack"/> fills it,
    /// <see cref="Bind"/> sends it), the same value the CPU twin <see cref="VisorRainLookModel.Composite"/> takes. Shared by
    /// <c>VisorRainStage</c> and the bundle builder's GPU checks (<c>asset-pipeline/UiVisorRainChecks.cs</c>; the builder
    /// compiles it as C# 9 in <c>Assets/Editor</c> beside the engine-free models), so both bind the same values under the
    /// same names and the twin and the shader are fed alike. Needs only UnityEngine; allocates nothing.
    /// </summary>
    internal static class VisorRainUniforms
    {
        /// <summary>
        /// Writes every field of <paramref name="frame"/> for one composite frame: the aspect, the stage height, one frame
        /// texel and one levelled-map texel (sizes below 1 read as 1), the helmet transform as given (the twin clamps it
        /// itself and <see cref="Bind"/> sends it clamped), the wetness and dryness, the bead layer by
        /// <see cref="VisorRainLookModel.BeadLayerOn"/> and the tile's mip by <see cref="VisorRainLookModel.TileLod"/> at the
        /// clamped helmet scale.
        /// </summary>
        internal static void Pack(ref VisorRainLookModel.Uniforms frame, int stageWidth, int stageHeight, float aspect,
            int levelledWidth, int levelledHeight, float helmetOffsetU, float helmetOffsetV, float helmetScale, float wetness,
            float dryness)
        {
            frame.Aspect = aspect;
            frame.StageHeight = stageHeight;
            frame.HeightTexelU = 1f / Math.Max(1, levelledWidth);
            frame.HeightTexelV = 1f / Math.Max(1, levelledHeight);
            frame.HelmetOffsetU = helmetOffsetU;
            frame.HelmetOffsetV = helmetOffsetV;
            frame.HelmetScale = helmetScale;
            frame.Wetness = wetness;
            frame.Dryness = dryness;
            frame.LayerOn = VisorRainLookModel.BeadLayerOn(wetness, dryness);
            frame.TileLod = VisorRainLookModel.TileLod(stageHeight, VisorHelmetSpaceModel.ClampScale(helmetScale));
            frame.FrameTexelU = 1f / Math.Max(1, stageWidth);
            frame.FrameTexelV = 1f / Math.Max(1, stageHeight);
        }

        /// <summary>The composite's per-frame vectors and aspect, from <paramref name="frame"/>, into its property block.</summary>
        internal static void Bind(MaterialPropertyBlock block, in VisorRainLookModel.Uniforms frame)
        {
            block.SetVector(Ids.SourceTexel, TexelVector(frame.FrameTexelU, frame.FrameTexelV));
            block.SetVector(Ids.RainTexel, TexelVector(frame.HeightTexelU, frame.HeightTexelV));
            block.SetFloat(Ids.Aspect, frame.Aspect);
            block.SetVector(Ids.Helmet, HelmetVector(in frame));
            block.SetVector(Ids.Wet, WetVector(in frame));
            block.SetVector(Ids.Lens, LensVector(frame.StageHeight));
        }

        /// <summary>
        /// <c>_VisorSourceTexel</c> (frame texel) or <c>_VisorRainTexel</c> (levelled-map texel): the texel, then its
        /// reciprocal, the map's size (the shader reads only the texel).
        /// </summary>
        internal static Vector4 TexelVector(float texelU, float texelV) => new Vector4(texelU, texelV, 1f / texelU, 1f / texelV);

        /// <summary><c>_VisorRainHelmet</c>: helmet offset u, offset v, scale, clamped as <see cref="VisorRainLookModel.Composite"/> clamps them, then 0.</summary>
        internal static Vector4 HelmetVector(in VisorRainLookModel.Uniforms frame) => new Vector4(
            VisorHelmetSpaceModel.ClampOffset(frame.HelmetOffsetU),
            VisorHelmetSpaceModel.ClampOffset(frame.HelmetOffsetV),
            VisorHelmetSpaceModel.ClampScale(frame.HelmetScale),
            0f);

        /// <summary><c>_VisorRainWet</c>: wetness, dryness, 1 = the bead layer is on, the bead tile's mip.</summary>
        internal static Vector4 WetVector(in VisorRainLookModel.Uniforms frame) =>
            new Vector4(frame.Wetness, frame.Dryness, frame.LayerOn ? 1f : 0f, frame.TileLod);

        /// <summary>The height shader's block: the drop and trail buffers, the frame aspect and this frame's trail keep factor.</summary>
        internal static void SetHeight(MaterialPropertyBlock block, ComputeBuffer drops, ComputeBuffer trails, float aspect, float trailKeep)
        {
            block.SetBuffer(Ids.Drops, drops);
            block.SetBuffer(Ids.Trails, trails);
            block.SetFloat(Ids.Aspect, aspect);
            block.SetFloat(Ids.TrailKeep, trailKeep);
        }

        /// <summary>The blur's fixed sigma, once per material.</summary>
        internal static void SetBlurConstants(Material material) => material.SetFloat(Ids.BlurSigma, VisorRainLookModel.BlurSigma);

        /// <summary>One blur draw's block: its source, the second source max-combined at <paramref name="sourceBWeight"/> (0 = not read) and the tap step in UV.</summary>
        internal static void SetBlur(MaterialPropertyBlock block, Texture source, Texture sourceB, float sourceBWeight, float stepU, float stepV)
        {
            block.SetTexture(Ids.Source, source);
            block.SetTexture(Ids.SourceB, sourceB);
            block.SetFloat(Ids.SourceBWeight, sourceBWeight);
            block.SetVector(Ids.BlurStep, new Vector4(stepU, stepV, 0f, 0f));
        }

        /// <summary>The levels' fixed remap, once per material.</summary>
        internal static void SetLevelsConstants(Material material) => material.SetVector(Ids.Levels, LevelsVector());

        /// <summary>The levels draw's block: its source and the zeroed outer texel ring of the levelled target of this size.</summary>
        internal static void SetLevels(MaterialPropertyBlock block, Texture source, int levelledWidth, int levelledHeight)
        {
            block.SetTexture(Ids.Source, source);
            block.SetVector(Ids.LevelsEdge, LevelsEdgeVector(levelledWidth, levelledHeight));
        }

        /// <summary>The composite's fixed vectors, once per material: the beads, the ring and the glint (the key light is a global).</summary>
        internal static void SetCompositeConstants(Material material)
        {
            material.SetVector(Ids.Bead, BeadVector());
            material.SetVector(Ids.Ring, RingVector());
            material.SetVector(Ids.Glint, GlintVector());
        }

        /// <summary><c>_VisorLevels</c>: in-black, in-white, out-black, out-white.</summary>
        internal static Vector4 LevelsVector() => new Vector4(
            VisorRainLookModel.LevelsInBlack, VisorRainLookModel.LevelsInWhite, VisorRainLookModel.LevelsOutBlack, VisorRainLookModel.LevelsOutWhite);

        /// <summary><c>_VisorLevelsEdge</c>: one texel of the levelled target (1 / width, 1 / height), 0, 0.</summary>
        internal static Vector4 LevelsEdgeVector(int levelledWidth, int levelledHeight) =>
            new Vector4(1f / Math.Max(1, levelledWidth), 1f / Math.Max(1, levelledHeight), 0f, 0f);

        /// <summary><c>_VisorRainLens</c> for a stage <paramref name="stageHeight"/> pixels high: the slope scale is 3 x stage height / 520.</summary>
        internal static Vector4 LensVector(float stageHeight) => new Vector4(
            VisorRainLookModel.Distortion,
            VisorRainLookModel.SlopeScalePerReference * stageHeight / VisorRainLookModel.SlopeReferenceHeight,
            VisorRainLookModel.TileBend,
            VisorRainLookModel.BendFullHeight);

        /// <summary><c>_VisorRainBead</c>: tile span, wipe, threshold softness, no-bead cut.</summary>
        internal static Vector4 BeadVector() => new Vector4(
            VisorRainLookModel.TileSpan, VisorRainLookModel.Wipe, VisorRainLookModel.ThresholdSoftness, VisorRainLookModel.NoBeadCut);

        /// <summary><c>_VisorRainRing</c>: from, to, dark, tile ring.</summary>
        internal static Vector4 RingVector() => new Vector4(
            VisorRainLookModel.RingFrom, VisorRainLookModel.RingTo, VisorRainLookModel.RingDark, VisorRainLookModel.TileRing);

        /// <summary><c>_VisorRainGlint</c>: power, floor, luminance gain, light gain.</summary>
        internal static Vector4 GlintVector() => new Vector4(
            VisorRainLookModel.GlintPower, VisorRainLookModel.GlintFloor, VisorRainLookModel.GlintLuminanceGain, VisorRainLookModel.LightGain);

        /// <summary>Shader property IDs of the four rain shaders, resolved on first use so no constructor touches the Unity API.</summary>
        internal static class Ids
        {
            // Several shaders: the source of the blur, the levels and the composite; the aspect of the height and the composite
            internal static readonly int Source = Shader.PropertyToID("_VisorSource");
            internal static readonly int Aspect = Shader.PropertyToID("_VisorAspect");

            // visor-rain-height.shader
            internal static readonly int Drops = Shader.PropertyToID("_VisorRainDrops");
            internal static readonly int Trails = Shader.PropertyToID("_VisorRainTrails");
            internal static readonly int TrailKeep = Shader.PropertyToID("_VisorTrailKeep");

            // visor-blur.shader
            internal static readonly int SourceB = Shader.PropertyToID("_VisorSourceB");
            internal static readonly int SourceBWeight = Shader.PropertyToID("_VisorSourceBWeight");
            internal static readonly int BlurStep = Shader.PropertyToID("_VisorBlurStep");
            internal static readonly int BlurSigma = Shader.PropertyToID("_VisorBlurSigma");

            // visor-levels.shader
            internal static readonly int Levels = Shader.PropertyToID("_VisorLevels");
            internal static readonly int LevelsEdge = Shader.PropertyToID("_VisorLevelsEdge");

            // visor-rain-composite.shader, per frame
            internal static readonly int RainHeight = Shader.PropertyToID("_VisorRainHeight");
            internal static readonly int RimMask = Shader.PropertyToID("_VisorRimMask");
            internal static readonly int RainTile = Shader.PropertyToID("_VisorRainTile");
            internal static readonly int SourceTexel = Shader.PropertyToID("_VisorSourceTexel");
            internal static readonly int RainTexel = Shader.PropertyToID("_VisorRainTexel");
            internal static readonly int Helmet = Shader.PropertyToID("_VisorRainHelmet");
            internal static readonly int Wet = Shader.PropertyToID("_VisorRainWet");
            internal static readonly int Lens = Shader.PropertyToID("_VisorRainLens");

            // visor-rain-composite.shader, once per material
            internal static readonly int Bead = Shader.PropertyToID("_VisorRainBead");
            internal static readonly int Ring = Shader.PropertyToID("_VisorRainRing");
            internal static readonly int Glint = Shader.PropertyToID("_VisorRainGlint");
        }
    }
}
