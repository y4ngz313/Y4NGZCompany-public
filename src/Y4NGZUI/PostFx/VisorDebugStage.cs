using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Y4NGZUI
{
    /// <summary>
    /// #1789 (W5-A): the developer views of <c>[Visor FX] Visor Debug View</c>, the last stage of the visor
    /// post-process. Active while the view is not Final and the blit shader <c>Hidden/Y4NGZ/Visor/Blit</c> loaded.
    /// Frame draws the stage source tinted cyan (blit mode 1), RainHeight the red channel of
    /// <see cref="VisorFrameInfo.RainHeight"/> in blue and RimMask the red channel of
    /// <see cref="VisorFrameInfo.RimMask"/> in magenta (mode 2). One Info line per change of view.
    /// </summary>
    internal sealed class VisorDebugStage : IVisorStage
    {
        // Blit shader properties (visor-blit.shader); the tint is a Vector property so linear colour space leaves it alone.
        private static readonly int SourceId = Shader.PropertyToID("_VisorSource");
        private static readonly int SourceScaleId = Shader.PropertyToID("_VisorSourceScale");
        private static readonly int TintId = Shader.PropertyToID("_VisorTint");
        private static readonly int ModeId = Shader.PropertyToID("_VisorMode");

        private const float ModeTintedCopy = 1f;
        private const float ModeChannelView = 2f;

        private static readonly Vector4 FrameTint = new Vector4(0.35f, 1f, 1f, 1f);
        private static readonly Vector4 RainHeightTint = new Vector4(0.2f, 0.6f, 1f, 1f);
        private static readonly Vector4 RimMaskTint = new Vector4(1f, 0f, 1f, 1f);
        private static readonly Vector4 UnitScale = new Vector4(1f, 1f, 1f, 1f);

        private MaterialPropertyBlock _block;
        private VisorDebugView _view = VisorDebugView.Final;

        public string Name => "Debug";

        /// <summary>Reads the configured view (and logs a change); the blit shader is looked up only for a view other than Final.</summary>
        public bool IsActive
        {
            get
            {
                VisorDebugView view = VisorPostFxSettings.DebugView;
                if (view != _view)
                {
                    _view = view;
                    VisorPostFxHost.Info($"debug view {view}");
                }

                return view != VisorDebugView.Final && VisorPostFxHost.BlitMaterial != null;
            }
        }

        public void Prepare(CommandBuffer cmd, in VisorFrameInfo frame)
        {
        }

        public void Render(CustomPassContext ctx, RTHandle source, RTHandle destination, in VisorFrameInfo frame)
        {
            Material material = VisorPostFxHost.BlitMaterial;
            if (material == null || destination == null)
                return;

            if (_block == null)
                _block = new MaterialPropertyBlock();

            switch (_view)
            {
                case VisorDebugView.RainHeight:
                    _block.SetTexture(SourceId, frame.RainHeight);
                    _block.SetVector(SourceScaleId, UnitScale);
                    _block.SetVector(TintId, RainHeightTint);
                    _block.SetFloat(ModeId, ModeChannelView);
                    break;
                case VisorDebugView.RimMask:
                    _block.SetTexture(SourceId, frame.RimMask);
                    _block.SetVector(SourceScaleId, UnitScale);
                    _block.SetVector(TintId, RimMaskTint);
                    _block.SetFloat(ModeId, ModeChannelView);
                    break;
                default:
                    _block.SetTexture(SourceId, (Texture)source);
                    _block.SetVector(SourceScaleId, VisorPostFxPass.UvScale(source));
                    _block.SetVector(TintId, FrameTint);
                    _block.SetFloat(ModeId, ModeTintedCopy);
                    break;
            }

            HDUtils.DrawFullScreen(ctx.cmd, material, destination, _block, VisorPostFxHost.BlitPass);
        }

        public void Reset()
        {
        }

        public void Dispose()
        {
            _block = null;
            _view = VisorDebugView.Final;
        }
    }
}
