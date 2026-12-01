using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace Y4NGZUI
{
    /// <summary>
    /// #1882 (R6-B): the blood canvas and the two draws of a blood frame: the canvas clear, the paint (previous canvas
    /// into the next) and the composite's bindings and draw. Shared by <c>VisorBloodStage</c> (which allocates the two
    /// canvases as RTHandles and draws the composite into its destination through HDRP) and the bundle builder's GPU
    /// checks, so the checks draw what the stage draws. Each draw here binds a fixed-size target whole and draws the
    /// fullscreen triangle (DrawProcedural, 3 vertices), which is what <c>HDUtils.DrawFullScreen</c> does for an
    /// unscaled RTHandle. Needs only UnityEngine and <see cref="VisorBloodUniforms"/>; allocates nothing.
    /// </summary>
    internal static class VisorBloodDraws
    {
        internal const int PaintPass = 0; // visor-blood-paint.shader has one pass, VisorBloodPaint
        internal const int CompositePass = 0; // visor-blood-composite.shader has one pass, VisorBloodComposite

        /// <summary>The canvas format: R thickness, G age in seconds, B live bead, A creature share; half float holds every age step exactly.</summary>
        internal const GraphicsFormat CanvasFormat = GraphicsFormat.R16G16B16A16_SFloat;

        /// <summary>The two canvases' names: the paint reads one and writes the other, and they swap each frame.</summary>
        internal static readonly string[] CanvasNames = { "_VisorBloodCanvasA", "_VisorBloodCanvasB" };

        // A fixed-size source samples at UV scale 1 (the composite's _VisorSourceScale.xy).
        private static readonly Vector4 UnitScale = new Vector4(1f, 1f, 0f, 0f);

        // VisorBloodTexel.Cleared as the clear colour: no blood, age at the cap.
        private static readonly Color ClearedColour = new Color(
            VisorBloodTexel.Cleared.Thickness, VisorBloodTexel.Cleared.Age, VisorBloodTexel.Cleared.Bead, VisorBloodTexel.Cleared.Share);

        /// <summary>Clears all of <paramref name="canvas"/> to <see cref="VisorBloodTexel.Cleared"/>: no blood anywhere, every age at the cap.</summary>
        internal static void ClearCanvas(CommandBuffer cmd, RenderTexture canvas)
        {
            cmd.SetRenderTarget(canvas, 0, CubemapFace.Unknown, -1);
            cmd.ClearRenderTarget(false, true, ClearedColour);
        }

        /// <summary>
        /// The paint: <paramref name="previous"/> canvas into all of <paramref name="next"/> (the same size), reading the
        /// rain height (black when none is published) and the stamps and vectors of <paramref name="uniforms"/>. The six
        /// maps and the constants are the material's (<see cref="VisorBloodUniforms.SetPaintConstants"/>).
        /// </summary>
        internal static void DrawPaint(CommandBuffer cmd, Material paint, MaterialPropertyBlock block, Texture previous, RenderTexture next,
            Texture rainHeight, VisorBloodUniforms uniforms)
        {
            block.SetTexture(VisorBloodUniforms.Ids.Canvas, previous);
            block.SetTexture(VisorBloodUniforms.Ids.RainHeight, rainHeight);
            uniforms.BindPaint(block);
            DrawFullScreen(cmd, paint, next, block, PaintPass);
        }

        /// <summary>
        /// The composite's per-frame bindings into <paramref name="block"/>: the frame <paramref name="source"/> at
        /// <paramref name="sourceScale"/>, the latest <paramref name="canvas"/>, the helmet <paramref name="rimMask"/> and
        /// the vectors of <paramref name="uniforms"/>. The constants are the material's
        /// (<see cref="VisorBloodUniforms.SetCompositeConstants"/>).
        /// </summary>
        internal static void BindComposite(MaterialPropertyBlock block, Texture source, Vector4 sourceScale, Texture canvas, Texture rimMask,
            VisorBloodUniforms uniforms)
        {
            block.SetTexture(VisorBloodUniforms.Ids.Source, source);
            block.SetVector(VisorBloodUniforms.Ids.SourceScale, sourceScale);
            block.SetTexture(VisorBloodUniforms.Ids.Canvas, canvas);
            block.SetTexture(VisorBloodUniforms.Ids.RimMask, rimMask);
            uniforms.BindComposite(block);
        }

        /// <summary>The composite of <paramref name="canvas"/> over a fixed-size <paramref name="source"/> into all of the fixed-size <paramref name="target"/>.</summary>
        internal static void DrawComposite(CommandBuffer cmd, Material composite, MaterialPropertyBlock block, Texture source, Texture canvas,
            Texture rimMask, RenderTexture target, VisorBloodUniforms uniforms)
        {
            BindComposite(block, source, UnitScale, canvas, rimMask, uniforms);
            DrawFullScreen(cmd, composite, target, block, CompositePass);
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
    }
}
