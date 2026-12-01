using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Y4NGZUI
{
    /// <summary>
    /// #1882 (R6-R): the four rain maps and the draws of a rain frame, in order (design note R6R-design-gate.md section 2):
    /// the height map cleared and the drop domes max-blended into it; the trail map cleared after a reset or reallocation,
    /// else decayed, and this step's trail stamps max-blended into it; the blur across (max of height and trail into the
    /// temp map) and down (back into the height map); the levels into the levelled map; the composite. All four maps are
    /// half the frame and in helmet space. Shared by <c>VisorRainStage</c> (which allocates the maps as RTHandles and draws
    /// the composite into its destination through HDRP) and the bundle builder's GPU checks, so both draw what the stage
    /// draws. Fullscreen draws go through <see cref="VisorFogDraws.DrawFullScreen"/> (a
    /// fixed-size target bound whole, the fullscreen triangle); the drops and the stamps draw <see cref="VerticesPerInstance"/>
    /// vertices per instance into the target bound just before. Needs only UnityEngine; allocates nothing per frame.
    /// </summary>
    internal static class VisorRainDraws
    {
        internal const int VerticesPerInstance = 6; // two triangles per drop dome or trail capsule

        // Pass names, and the contract pass indices used when FindPass misses
        internal const string DropsPassName = "VisorRainDrops"; // visor-rain-height.shader
        internal const int DropsPassIndex = 0;
        internal const string TrailPassName = "VisorRainTrail"; // visor-rain-height.shader
        internal const int TrailPassIndex = 1;
        internal const string DecayPassName = "VisorRainDecay"; // visor-rain-height.shader
        internal const int DecayPassIndex = 2;
        internal const string BlurPassName = "VisorBlur"; // visor-blur.shader, one pass
        internal const int BlurPassIndex = 0;
        internal const string LevelsPassName = "VisorLevels"; // visor-levels.shader, one pass
        internal const int LevelsPassIndex = 0;
        internal const string CompositePassName = "VisorRainComposite"; // visor-rain-composite.shader, one pass
        internal const int CompositePassIndex = 0;

        // RT slots: four maps half the frame's size, R16
        internal const int Height = 0; // the drop domes, then the blurred max(height, trail)
        internal const int Trail = 1; // the persistent wet trail
        internal const int Temp = 2; // the blur across
        internal const int Levelled = 3; // the levelled height the composite reads, published as RainHeight
        internal const int TargetCount = 4;

        // The blur's second source: the trail counts in full in the max across; the blur down reads one source only.
        private const float TrailWeight = 1f;
        private const float NoSecondSource = 0f;

        // Draws every frame whatever the drops and stamps: blur across, blur down, levels.
        private const int FixedDraws = 3;

        /// <summary>The four maps' names, by slot.</summary>
        internal static readonly string[] TargetNames = { "_VisorRainHeight", "_VisorRainTrail", "_VisorRainTemp", "_VisorRainLevelled" };

        /// <summary>The pass indices of the four rain materials, looked up by name once (<see cref="Find"/>).</summary>
        internal struct Passes
        {
            internal int Drops;
            internal int Trail;
            internal int Decay;
            internal int Blur;
            internal int Levels;
            internal int Composite;

            /// <summary>Each pass by its name, or its contract index when the name is not found.</summary>
            internal static Passes Find(Material height, Material blur, Material levels, Material composite) => new Passes
            {
                Drops = FindPass(height, DropsPassName, DropsPassIndex),
                Trail = FindPass(height, TrailPassName, TrailPassIndex),
                Decay = FindPass(height, DecayPassName, DecayPassIndex),
                Blur = FindPass(blur, BlurPassName, BlurPassIndex),
                Levels = FindPass(levels, LevelsPassName, LevelsPassIndex),
                Composite = FindPass(composite, CompositePassName, CompositePassIndex),
            };
        }

        /// <summary>The pass named <paramref name="name"/>, or <paramref name="contractIndex"/> when the material has none of that name.</summary>
        internal static int FindPass(Material material, string name, int contractIndex)
        {
            int pass = material.FindPass(name);
            return pass >= 0 ? pass : contractIndex;
        }

        /// <summary>The size of every rain map for a <paramref name="width"/> x <paramref name="height"/> frame: half of it, rounded down, at least 1.</summary>
        internal static void TargetSize(int width, int height, out int targetWidth, out int targetHeight)
        {
            targetWidth = Math.Max(1, width / 2);
            targetHeight = Math.Max(1, height / 2);
        }

        /// <summary>
        /// Every draw before the composite, in order, into the four maps of <paramref name="targets"/> (by slot): the drops
        /// (<see cref="DrawDrops"/>), the trail (<see cref="DrawTrail"/>, cleared when <paramref name="clearTrail"/>), the
        /// blur (<see cref="Blur"/>) and the levels (<see cref="Levels"/>). <paramref name="heightBlock"/> holds the height
        /// shader's values (<see cref="VisorRainUniforms.SetHeight"/>). Returns the number of draws (clears not counted): 3
        /// to 6.
        /// </summary>
        internal static int DrawMaps(CommandBuffer cmd, Material heightMaterial, Material blurMaterial, Material levelsMaterial,
            in Passes passes, MaterialPropertyBlock heightBlock, MaterialPropertyBlock blurBlock, MaterialPropertyBlock levelsBlock,
            RenderTexture[] targets, int dropCount, int stampCount, bool clearTrail)
        {
            int draws = DrawDrops(cmd, heightMaterial, passes.Drops, heightBlock, targets[Height], dropCount);
            draws += DrawTrail(cmd, heightMaterial, passes.Decay, passes.Trail, heightBlock, targets[Trail], stampCount, clearTrail);
            Blur(cmd, blurMaterial, passes.Blur, blurBlock, targets[Height], targets[Trail], targets[Temp]);
            Levels(cmd, levelsMaterial, passes.Levels, levelsBlock, targets[Height], targets[Levelled]);
            return draws + FixedDraws;
        }

        /// <summary>
        /// (0) The height map cleared to dry glass, then (1) one dome per drop, <paramref name="dropCount"/> instances of
        /// the drops pass max-blended into it; no draw without drops. Returns the number of draws, 0 or 1.
        /// </summary>
        internal static int DrawDrops(CommandBuffer cmd, Material heightMaterial, int dropsPass, MaterialPropertyBlock heightBlock,
            RenderTexture height, int dropCount)
        {
            Clear(cmd, height);
            if (dropCount <= 0)
                return 0;

            cmd.DrawProcedural(Matrix4x4.identity, heightMaterial, dropsPass, MeshTopology.Triangles,
                dropCount * VerticesPerInstance, 1, heightBlock);
            return 1;
        }

        /// <summary>
        /// (2) The trail map cleared (<paramref name="clear"/>: after a reset or a reallocation) or else decayed by the keep
        /// factor, either way left bound, then (3) this step's <paramref name="stampCount"/> trail capsules max-blended into
        /// it; no stamp draw without stamps. Returns the number of draws, 0 to 2.
        /// </summary>
        internal static int DrawTrail(CommandBuffer cmd, Material heightMaterial, int decayPass, int trailPass,
            MaterialPropertyBlock heightBlock, RenderTexture trail, int stampCount, bool clear)
        {
            int draws = 0;
            if (clear)
            {
                Clear(cmd, trail);
            }
            else
            {
                VisorFogDraws.DrawFullScreen(cmd, heightMaterial, trail, heightBlock, decayPass);
                draws++;
            }

            if (stampCount > 0)
            {
                cmd.DrawProcedural(Matrix4x4.identity, heightMaterial, trailPass, MeshTopology.Triangles,
                    stampCount * VerticesPerInstance, 1, heightBlock);
                draws++;
            }

            return draws;
        }

        /// <summary>
        /// (4) The blur across of max(<paramref name="height"/>, <paramref name="trail"/>) into <paramref name="temp"/>, then
        /// (5) the blur down of <paramref name="temp"/> back into <paramref name="height"/>, one map texel per tap.
        /// </summary>
        internal static void Blur(CommandBuffer cmd, Material blurMaterial, int blurPass, MaterialPropertyBlock blurBlock,
            RenderTexture height, RenderTexture trail, RenderTexture temp)
        {
            VisorRainUniforms.SetBlur(blurBlock, height, trail, TrailWeight, 1f / height.width, 0f);
            VisorFogDraws.DrawFullScreen(cmd, blurMaterial, temp, blurBlock, blurPass);
            VisorRainUniforms.SetBlur(blurBlock, temp, Texture2D.blackTexture, NoSecondSource, 0f, 1f / height.height);
            VisorFogDraws.DrawFullScreen(cmd, blurMaterial, height, blurBlock, blurPass);
        }

        /// <summary>(6) The levels of <paramref name="height"/> into <paramref name="levelled"/>, its outer texel ring 0.</summary>
        internal static void Levels(CommandBuffer cmd, Material levelsMaterial, int levelsPass, MaterialPropertyBlock levelsBlock,
            RenderTexture height, RenderTexture levelled)
        {
            VisorRainUniforms.SetLevels(levelsBlock, height, levelled.width, levelled.height);
            VisorFogDraws.DrawFullScreen(cmd, levelsMaterial, levelled, levelsBlock, levelsPass);
        }

        /// <summary>
        /// The composite's per-frame bindings into <paramref name="block"/>: the frame, the levelled height (black while
        /// none is drawn), the rim mask, the bead tile (bound whether or not the bead layer is on; the shader reads it only
        /// while it is) and the per-frame vectors of <paramref name="frame"/> (<see cref="VisorRainUniforms.Bind"/>).
        /// </summary>
        internal static void BindComposite(MaterialPropertyBlock block, Texture source, Texture levelled, Texture rimMask, Texture tile,
            in VisorRainLookModel.Uniforms frame)
        {
            block.SetTexture(VisorRainUniforms.Ids.Source, source);
            block.SetTexture(VisorRainUniforms.Ids.RainHeight, levelled);
            block.SetTexture(VisorRainUniforms.Ids.RimMask, rimMask);
            block.SetTexture(VisorRainUniforms.Ids.RainTile, tile);
            VisorRainUniforms.Bind(block, in frame);
        }

        /// <summary>(7) The composite into a fixed-size <paramref name="destination"/>: <see cref="BindComposite"/>, then the fullscreen triangle.</summary>
        internal static void DrawComposite(CommandBuffer cmd, Material compositeMaterial, int compositePass, MaterialPropertyBlock block,
            RenderTexture destination, Texture source, Texture levelled, Texture rimMask, Texture tile, in VisorRainLookModel.Uniforms frame)
        {
            BindComposite(block, source, levelled, rimMask, tile, in frame);
            VisorFogDraws.DrawFullScreen(cmd, compositeMaterial, destination, block, compositePass);
        }

        /// <summary>Binds <paramref name="target"/> whole (mip 0, every slice, no viewport) and clears it to 0.</summary>
        private static void Clear(CommandBuffer cmd, RenderTexture target)
        {
            cmd.SetRenderTarget(target, 0, CubemapFace.Unknown, -1);
            cmd.ClearRenderTarget(false, true, Color.clear);
        }
    }
}
