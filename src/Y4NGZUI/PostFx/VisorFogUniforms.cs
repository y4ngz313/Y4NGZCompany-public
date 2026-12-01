using UnityEngine;

namespace Y4NGZUI
{
    /// <summary>
    /// #1882 (R6-F, R6-C): the fog composite's uniforms. Per frame it packs the simulation and the frame into the seven
    /// vectors <c>VisorFogStage</c> binds (<see cref="Pack"/>, then <see cref="SetFrostMelt"/>, <see cref="Bind"/>); once
    /// per material it sets the models' constants and the nine textures (<see cref="SetMaterialConstants"/>). Shared by
    /// the stage and the offline preview
    /// (<c>asset-pipeline/UiVisorFogPreview.cs</c>, which compiles this file beside the engine-free models), so both bind
    /// the same values under the same names. Needs only UnityEngine; packing allocates nothing.
    /// </summary>
    internal struct VisorFogUniforms
    {
        /// <summary><c>_VisorFogFrame</c>: haze, frost front (<see cref="VisorFogModel.FrostFront"/>, 0 to 1), strength, aspect.</summary>
        internal Vector4 Frame;

        /// <summary><c>_VisorFogFront</c>: arrive front, clear front, 1 = steam source, 1 = side map mirrored.</summary>
        internal Vector4 Front;

        /// <summary><c>_VisorFogHelmet</c>: helmet offset u, offset v, scale (sanitised), thickness phase.</summary>
        internal Vector4 Helmet;

        /// <summary><c>_VisorFogRim</c>: rim share, centre thickness (1 without a rim), rim shadow darkness (0 without a rim), 1 = the glass edge joins rimNear (0 without a rim).</summary>
        internal Vector4 Rim;

        /// <summary><c>_VisorFogBloom</c>: bloom front, 1 = the bloom's side map mirrored, frost melt (0 to 1; 0 from <see cref="Pack"/>, set by <see cref="SetFrostMelt"/>).</summary>
        internal Vector4 Bloom;

        /// <summary><c>_VisorFogBreath</c>: breath front, breath weight.</summary>
        internal Vector4 Breath;

        /// <summary><c>_VisorFogBreathRect</c>: u0, v0, width, height in helmet UV.</summary>
        internal Vector4 BreathRect;

        /// <summary>The helmet offset across as packed (<see cref="VisorHelmetSpaceModel.ClampOffset"/>), for the probe.</summary>
        internal float HelmetOffsetU;

        /// <summary>The helmet offset up as packed (<see cref="VisorHelmetSpaceModel.ClampOffset"/>), for the probe.</summary>
        internal float HelmetOffsetV;

        /// <summary>The helmet scale as packed (<see cref="VisorHelmetSpaceModel.ClampScale"/>), for the probe.</summary>
        internal float HelmetScale;

        /// <summary>The live rim's share of the orders as packed, for the probe.</summary>
        internal float RimShare;

        /// <summary>
        /// This frame's uniforms from the simulation state and the frame. The frost goes in as its front
        /// (<see cref="VisorFogModel.FrostFront"/>) and the frost melt as 0: a caller with a melt sets it after this with
        /// <see cref="SetFrostMelt"/>. The helmet transform is sanitised by
        /// <see cref="VisorHelmetSpaceModel.ClampOffset"/> and <see cref="VisorHelmetSpaceModel.ClampScale"/>, the clamps the
        /// model's own coordinates use; without a rim (<paramref name="hasRim"/> false) the authored maps alone shape the
        /// fog, evenly thick, with no rim shade and no glass edge term.
        /// </summary>
        internal void Pack(float haze, float frost, float strength, float arriveFront, float clearFront, bool steamSource,
            bool mirror, float bloomSeconds, bool bloomMirror, float breathPhase01, float breathEnvelope, double fogTime,
            float aspect, float helmetOffsetU, float helmetOffsetV, float helmetScale, bool hasRim)
        {
            Frame = new Vector4(haze, VisorFogModel.FrostFront(frost), strength, aspect);
            Front = new Vector4(arriveFront, clearFront, steamSource ? 1f : 0f, mirror ? 1f : 0f);

            HelmetOffsetU = VisorHelmetSpaceModel.ClampOffset(helmetOffsetU);
            HelmetOffsetV = VisorHelmetSpaceModel.ClampOffset(helmetOffsetV);
            HelmetScale = VisorHelmetSpaceModel.ClampScale(helmetScale);
            Helmet = new Vector4(HelmetOffsetU, HelmetOffsetV, HelmetScale, VisorFogModel.ThicknessPhase(fogTime));

            RimShare = VisorFogFrontModel.RimShare(hasRim);
            Rim = new Vector4(
                RimShare,
                hasRim ? VisorFogModel.CentreThickness : 1f,
                hasRim ? VisorFogModel.RimShadowDarkness(haze, strength) : 0f,
                hasRim ? 1f : 0f);

            // The steam bloom on the side map, mirrored for a valve on the right, and no frost melt until SetFrostMelt; the
            // breath patch above the mouth.
            Bloom = new Vector4(VisorFogFrontModel.BloomFront(bloomSeconds), bloomMirror ? 1f : 0f, 0f, 0f);
            Breath = new Vector4(VisorFogFrontModel.BreathFront(breathPhase01), VisorFogFrontModel.BreathWeight(breathEnvelope), 0f, 0f);
            VisorFogFrontModel.BreathRect(aspect, out float breathU0, out float breathV0, out float breathWidth, out float breathHeight);
            BreathRect = new Vector4(breathU0, breathV0, breathWidth, breathHeight);
        }

        /// <summary>
        /// The frost melt (<see cref="VisorFrostMelt.Melt"/>) into <c>_VisorFogBloom.z</c>, clamped to [0, 1] with NaN as 0.
        /// Call it after <see cref="Pack"/>, which resets it to 0.
        /// </summary>
        internal void SetFrostMelt(float melt)
        {
            Bloom.z = VisorFogModel.Clamp01(melt);
        }

        /// <summary>
        /// Replaces the breath patch <see cref="Pack"/> wrote: the front (0 to 1 on the breath order), the weight and the
        /// helmet-UV rectangle. Call it after <see cref="Pack"/>; NaN reads as 0.
        /// </summary>
        internal void SetBreath(float front, float weight, float u0, float v0, float width, float height)
        {
            Breath = new Vector4(VisorFogModel.Clamp01(front), Mathf.Max(0f, VisorFogModel.IsFinite(weight) ? weight : 0f), 0f, 0f);
            BreathRect = new Vector4(u0, v0, width, height);
        }

        /// <summary>The seven per-frame vectors into the composite's property block.</summary>
        internal readonly void Bind(MaterialPropertyBlock block)
        {
            block.SetVector(Ids.FogFrame, Frame);
            block.SetVector(Ids.Front, Front);
            block.SetVector(Ids.Helmet, Helmet);
            block.SetVector(Ids.Rim, Rim);
            block.SetVector(Ids.Bloom, Bloom);
            block.SetVector(Ids.Breath, Breath);
            block.SetVector(Ids.BreathRect, BreathRect);
        }

        /// <summary>The models' constants and the nine textures, once per material: the composite's single source of truth.</summary>
        internal static void SetMaterialConstants(Material material, Texture noiseHi, Texture noiseMid, Texture noiseLo,
            Texture frostCrystals, Texture orderRim, Texture orderSide, Texture orderClear, Texture orderBreath, Texture condensation)
        {
            material.SetVector(Ids.Tiling, new Vector4(
                VisorFogModel.NoiseHiTiling, VisorFogModel.NoiseMidTiling, VisorFogModel.NoiseLoTiling, 0f));
            material.SetVector(Ids.Weights, new Vector4(
                VisorFogModel.NoiseHiWeight, VisorFogModel.NoiseMidWeight, VisorFogModel.NoiseLoWeight, VisorFogModel.CondensationTiling));
            material.SetVector(Ids.Shape, new Vector4(
                VisorFogModel.MaxOpacity, VisorFogFrontModel.ClearDepth, VisorFogBeadModel.BeadClear, VisorFogBeadModel.BeadClearGain));
            material.SetVector(Ids.FrontShape, new Vector4(
                VisorFogFrontModel.FrontDepth, VisorFogFrontModel.FrontEdge, VisorFogFrontModel.FrontEdgeOpacity, VisorFogFrontModel.FrontRagged));
            material.SetVector(Ids.Noise, new Vector4(
                VisorFogModel.NoiseDepth, VisorFogModel.NoiseContrast, VisorFogModel.FrostedDensity, VisorFogModel.FrostedDensityFull));
            material.SetVector(Ids.FrostParams, new Vector4(VisorFogModel.FrostOpacity, 0f, 0f, 0f));
            material.SetVector(Ids.Colour, new Vector4(
                VisorFogModel.FogGrey, VisorFogModel.GreyMix, VisorFogModel.NightCap, VisorFogModel.GlowGain));
            material.SetVector(Ids.Layer, new Vector4(
                VisorFogModel.ThicknessDepth, VisorFogFrontModel.BloomOpacity, VisorFogModel.ScatterStrength, VisorFogModel.WideBlurFull));
            material.SetVector(Ids.RimShape, new Vector4(
                VisorFogFrontModel.SoftRimGain, VisorFogModel.RimShadowStart, VisorFogModel.RimShadowFull, VisorFogModel.RimBlur));
            material.SetVector(Ids.GlassEdge, new Vector4(
                VisorFogFrontModel.GlassEdgeReach, VisorFogFrontModel.GlassEdgeSideGap, VisorFogFrontModel.GlassEdgeBottomGap,
                VisorFogFrontModel.GlassEdgeTopGap));
            material.SetVector(Ids.Edge, new Vector4(
                VisorFogFrontModel.EdgePeakCover, VisorFogFrontModel.EdgeEndCover, VisorFogFrontModel.EdgeBendPerSlope, VisorFogFrontModel.EdgeHighlight));
            material.SetVector(Ids.EdgeFade, new Vector4(
                VisorFogFrontModel.EdgeHighlightScene, VisorFogFrontModel.EdgeRimFadeStart, VisorFogFrontModel.EdgeRimFadeEnd, VisorFogFrontModel.EdgeBendMax));
            material.SetTexture(Ids.NoiseHi, noiseHi);
            material.SetTexture(Ids.NoiseMid, noiseMid);
            material.SetTexture(Ids.NoiseLo, noiseLo);
            material.SetTexture(Ids.Frost, frostCrystals);
            material.SetTexture(Ids.OrderRim, orderRim);
            material.SetTexture(Ids.OrderSide, orderSide);
            material.SetTexture(Ids.OrderClear, orderClear);
            material.SetTexture(Ids.OrderBreath, orderBreath);
            material.SetTexture(Ids.Condensation, condensation);
        }

        /// <summary>Shader property IDs of both fog shaders, resolved on first use so no constructor touches the Unity API.</summary>
        internal static class Ids
        {
            // Both shaders (in the composite shader, the rim spread's source)
            internal static readonly int Source = Shader.PropertyToID("_VisorSource");

            // visor-downsample.shader
            internal static readonly int SourceTexel = Shader.PropertyToID("_VisorSourceTexel");
            internal static readonly int Spread = Shader.PropertyToID("_VisorSpread");
            internal static readonly int Threshold = Shader.PropertyToID("_VisorThreshold");

            // visor-fog-composite.shader, per frame
            internal static readonly int Half = Shader.PropertyToID("_VisorHalf");
            internal static readonly int Quarter = Shader.PropertyToID("_VisorQuarter");
            internal static readonly int Ambient = Shader.PropertyToID("_VisorAmbient");
            internal static readonly int Glow = Shader.PropertyToID("_VisorGlow");
            internal static readonly int RimMask = Shader.PropertyToID("_VisorRimMask");
            internal static readonly int SoftRim = Shader.PropertyToID("_VisorSoftRim");
            internal static readonly int RainHeight = Shader.PropertyToID("_VisorRainHeight");
            internal static readonly int FogFrame = Shader.PropertyToID("_VisorFogFrame");
            internal static readonly int Front = Shader.PropertyToID("_VisorFogFront");
            internal static readonly int Helmet = Shader.PropertyToID("_VisorFogHelmet");
            internal static readonly int Rim = Shader.PropertyToID("_VisorFogRim");
            internal static readonly int Bloom = Shader.PropertyToID("_VisorFogBloom");
            internal static readonly int Breath = Shader.PropertyToID("_VisorFogBreath");
            internal static readonly int BreathRect = Shader.PropertyToID("_VisorFogBreathRect");

            // visor-fog-composite.shader, the rim spread (pass 1), per draw
            internal static readonly int SpreadStep = Shader.PropertyToID("_VisorSpreadStep");
            internal static readonly int SpreadFalloff = Shader.PropertyToID("_VisorSpreadFalloff");

            // visor-fog-composite.shader, once per material
            internal static readonly int NoiseHi = Shader.PropertyToID("_VisorNoiseHi");
            internal static readonly int NoiseMid = Shader.PropertyToID("_VisorNoiseMid");
            internal static readonly int NoiseLo = Shader.PropertyToID("_VisorNoiseLo");
            internal static readonly int Frost = Shader.PropertyToID("_VisorFrost");
            internal static readonly int OrderRim = Shader.PropertyToID("_VisorFogOrderRim");
            internal static readonly int OrderSide = Shader.PropertyToID("_VisorFogOrderSide");
            internal static readonly int OrderClear = Shader.PropertyToID("_VisorFogOrderClear");
            internal static readonly int OrderBreath = Shader.PropertyToID("_VisorFogOrderBreath");
            internal static readonly int Condensation = Shader.PropertyToID("_VisorFogCondensation");
            internal static readonly int Tiling = Shader.PropertyToID("_VisorFogTiling");
            internal static readonly int Weights = Shader.PropertyToID("_VisorFogWeights");
            internal static readonly int Shape = Shader.PropertyToID("_VisorFogShape");
            internal static readonly int FrontShape = Shader.PropertyToID("_VisorFogFrontShape");
            internal static readonly int Noise = Shader.PropertyToID("_VisorFogNoise");
            internal static readonly int FrostParams = Shader.PropertyToID("_VisorFogFrostParams");
            internal static readonly int Colour = Shader.PropertyToID("_VisorFogColour");
            internal static readonly int Layer = Shader.PropertyToID("_VisorFogLayer");
            internal static readonly int RimShape = Shader.PropertyToID("_VisorFogRimShape");
            internal static readonly int GlassEdge = Shader.PropertyToID("_VisorFogGlassEdge");
            internal static readonly int Edge = Shader.PropertyToID("_VisorFogEdge");
            internal static readonly int EdgeFade = Shader.PropertyToID("_VisorFogEdgeFade");
        }
    }
}
