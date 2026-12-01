using System;
using System.Globalization;
using GameNetcodeStuff;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Y4NGZUI
{
    /// <summary>
    /// The Glass slot of the visor post-process, the first stage and the only one that draws on a clean visor, so the
    /// marks on the glass composite over it unbent: the glass itself (<see cref="VisorGlassState"/>), built on the glass
    /// field the rim mask pass gathers from the live helmet's brow and chin (<see cref="VisorRimMaskPass.RenderField"/>).
    /// One pass of <c>Hidden/Y4NGZ/Visor/Glass</c>. Only the lip band along the frame changes the view: there it bends
    /// through the glass's lip with a faint colour edge (<c>[Helmet] Rim Bend</c>), darkens and tints cooler, a thin bevel
    /// line along the helmet's edge (read smooth from the half-size rim mask) catches the light reaching the glass, each
    /// times <c>Glass Depth</c>. One broad sheen slides across the glass as the view turns (<c>Rim Sheen</c>), held to a few
    /// display levels outside the lip band. The marks fixed on the glass ride the helmet's sway (<c>_Y4HelmetRig</c>). It
    /// scatters a very bright light on the glass as a soft veil and a short streak (<c>[Helmet] Glare</c>,
    /// <c>Glare Threshold</c>), held to a light budget: every <see cref="VisorGlareBudget.ReadbackInterval"/> frames the
    /// stage reads the smallest glare level back (<c>AsyncGPUReadback</c>) and scales the glare by
    /// <see cref="VisorGlareBudget.Scale"/> of its mean, so a frame full of bright surface glares like a modest light. The
    /// wear map (<c>helmet/wear</c>, <c>Glass Wear</c>) shows only where the glare or, faintly, the sheen lights it:
    /// never in flat light. The glare's light is a bright-pass chain of nine small RTs drawn with
    /// <c>Hidden/Y4NGZ/Visor/Downsample</c>; strengths, sizes, the chain and the bindings are <see cref="VisorGlassDraws"/>.
    /// <para>
    /// Active while helmet immersion is on (<see cref="HelmetSettings.Immersion"/>), the local player alive and controlled
    /// and Glass Depth or Glare above 0; the settings are read every tick, so a change applies at once. With Glare 0 the
    /// glare chain is neither drawn nor allocated (released if it was) and the composite reads none of it; with Glass
    /// Depth 0 the glass is flat and only the glare and the wear draw; with both 0 or helmet immersion off the stage is
    /// inactive and holds no RT. Without either shader it stays off with one Info line;
    /// without the wear map the wear is off. While the local player uses the ship terminal the rim bend flattens and the
    /// glare halves over a quarter second of real time, and both return on leaving (<see cref="VisorTerminalGlass"/>); the
    /// saved settings are untouched. Client-local presentation: every input is the local player's own view, so
    /// there is nothing to sync, late join included.
    /// </para>
    /// </summary>
    internal sealed class VisorGlassStage : IVisorStage
    {
        private const string PassName = "VisorGlass";

        private readonly RTHandle[] _glareTargets = new RTHandle[VisorGlassDraws.GlareTargetCount];
        private readonly RenderTexture[] _glareTextures = new RenderTexture[VisorGlassDraws.GlareTargetCount];
        private Texture2D _wear;
        private bool _resolved;
        private Material _composite;
        private Material _downsample;
        private int _pass;
        private MaterialPropertyBlock _chainBlock;
        private MaterialPropertyBlock _compositeBlock;
        private int _glareWidth;
        private int _glareHeight;
        private GraphicsFormat _glareFormat;
        private bool _active;
        private VisorRimSource? _loggedRim; // the rim source the last rim line named; null until this activation draws

        // The glare budget. One readback at a time, answered through one shared callback that cannot tell requests apart.
        // Releasing the glare chain bumps the generation and forgets the measurement, so a reply arriving while no request
        // is pending, or after a resize, is ignored; but a reply from before a release can be taken as the answer to the
        // next request when the chain comes back at the same size. The next reply, ReadbackInterval frames later, corrects it.
        private readonly Action<AsyncGPUReadbackRequest> _onReadback;
        private bool _readbackPending;
        private int _readbackGeneration;
        private int _pendingGeneration;
        private int _pendingFrame;
        private int _pendingWidth;
        private int _pendingHeight;
        private int _nextReadbackFrame;
        private int _readbackFailures;
        private bool _fixedScale; // no readback on this GPU, or it kept failing: the scale stays VisorGlareBudget.FallbackScale
        private bool _measured;
        private float _measuredMean;
        private float _glareScale = 1f;
        private int _loggedBand = -1;
        private float _loggedAt; // Time.unscaledTime of the last scale line

        // The settings of this tick: IsActive reads them, Render draws with them the same frame.
        private float _depth;
        private float _glare;
        private float _rimBend;
        private float _rimSheen;
        private float _glassWear;
        private float _threshold;
        private float _terminalEase; // 0 away from the terminal, 1 at it: flattens the rim bend and halves the glare (VisorTerminalGlass)

        internal VisorGlassStage()
        {
            _onReadback = OnReadback;
        }

        public string Name => "Glass";

        /// <summary>
        /// Helmet immersion on, then reads the settings: the local player alive and controlled, Glass Depth or Glare above
        /// 0, and both shaders loaded. Releases the glare chain while the glare is off or the stage inactive. Logs one line
        /// when it flips.
        /// </summary>
        public bool IsActive
        {
            get
            {
                bool active = HelmetSettings.Immersion;
                PlayerControllerB local = null;
                if (active)
                {
                    _depth = HelmetSettings.GlassDepth;
                    _glare = HelmetSettings.Glare;
                    _rimBend = HelmetSettings.RimBend;
                    _rimSheen = HelmetSettings.RimSheen;
                    _glassWear = HelmetSettings.GlassWear;
                    _threshold = HelmetSettings.GlareThreshold;
                    local = VisorPostFxHost.LocalPlayer;
                    active = local != null
                        && !local.isPlayerDead
                        && local.isPlayerControlled
                        && (_depth > 0f || _glare > 0f)
                        && MaterialsReady();
                }
                _terminalEase = VisorTerminalGlass.Step(_terminalEase, active, active && HelmetRig.AtTerminal(local),
                    Time.unscaledDeltaTime);
                if (!active || !(_glare > 0f))
                    ReleaseGlareTargets();
                if (!active)
                    _loggedRim = null;

                if (active != _active)
                {
                    _active = active;
                    VisorPostFxHost.Info(active
                        ? string.Format(CultureInfo.InvariantCulture,
                            "glass stage active=True depth={0:F2} rimBend={1:F2} rimSheen={2:F2} glare={3:F2} wear={4:F2} threshold={5:F2} "
                            + "glareThreshold={6:F2}",
                            _depth, _rimBend, _rimSheen, _glare, _glassWear, _threshold, VisorGlassDraws.Threshold(_threshold))
                        : "glass stage active=False");
                }

                return active;
            }
        }

        public void Prepare(CommandBuffer cmd, in VisorFrameInfo frame)
        {
        }

        /// <summary>
        /// With the glare on, the glare chain (nine small draws), a readback of its smallest level when one is due, and the
        /// glare scale; then the composite over <paramref name="source"/> into all of <paramref name="destination"/>. The
        /// glass field and its shape are the globals <see cref="VisorGlassState.Apply"/> set for this frame.
        /// </summary>
        public void Render(CustomPassContext ctx, RTHandle source, RTHandle destination, in VisorFrameInfo frame)
        {
            RenderTexture sourceTexture = source != null ? source.rt : null;
            if (sourceTexture == null || destination == null)
                return;

            CommandBuffer cmd = ctx.cmd;
            if (_composite == null || _downsample == null)
            {
                // IsActive saw both materials this tick; should one be gone by now, still fill the destination.
                CopyThrough(cmd, source, destination);
                return;
            }

            Texture black = Texture2D.blackTexture;
            VisorRimSource rimSource = VisorPostFxHost.RimSource;
            if (_loggedRim != rimSource)
            {
                _loggedRim = rimSource;
                VisorPostFxHost.Info(string.Format(CultureInfo.InvariantCulture,
                    "glass stage rim={0} lip={1:F3} reach={2:F3} wear={3}", rimSource, VisorGlassDraws.LipHeights,
                    VisorGlassDraws.ReachHeights, _wear != null ? "loaded" : "missing"));
            }

            Texture streak = black;
            Texture veil = black;
            Texture wide = black;
            if (_glare > 0f)
            {
                if (_chainBlock == null)
                    _chainBlock = new MaterialPropertyBlock();
                EnsureGlareTargets(sourceTexture.width, sourceTexture.height, sourceTexture.graphicsFormat);
                VisorGlassDraws.DrawBright(cmd, _downsample, VisorFogDraws.DownsamplePass, sourceTexture, _glareTextures,
                    VisorGlassDraws.Threshold(_threshold), _chainBlock);
                streak = _glareTextures[VisorGlassDraws.Streak];
                veil = _glareTextures[VisorGlassDraws.Veil];
                wide = _glareTextures[VisorGlassDraws.Wide];
                RequestMeasure(cmd);
                UpdateGlareScale(frame.DeltaTime);
            }

            // The rain stage's height counts only while it publishes a wet glass. The glare's strengths take the budget's scale.
            Texture rainHeight = frame.RainHeight;
            float wetness = rainHeight != null ? frame.RainWetness : 0f;
            var helmet = new Vector4(
                VisorHelmetSpaceModel.ClampOffset(frame.HelmetOffsetU),
                VisorHelmetSpaceModel.ClampOffset(frame.HelmetOffsetV),
                VisorHelmetSpaceModel.ClampScale(frame.HelmetScale),
                frame.Aspect);

            if (_compositeBlock == null)
                _compositeBlock = new MaterialPropertyBlock();
            VisorGlassDraws.BindComposite(_compositeBlock, sourceTexture, VisorPostFxPass.UvScale(source),
                frame.RimMask != null ? frame.RimMask : black, rainHeight != null ? rainHeight : black, streak, veil, wide, _wear,
                helmet, _depth, VisorTerminalGlass.RimBend(_rimBend, _terminalEase), _rimSheen,
                VisorTerminalGlass.Glare(_glare * _glareScale, _terminalEase), wetness, _glassWear, VisorGlassState.Daylight);
            HDUtils.DrawFullScreen(cmd, _composite, destination, _compositeBlock, _pass);
        }

        /// <summary>The source unchanged into the destination: through the shared blit (mode 0) when it loaded, else HDRP's own blit, so the destination is always filled.</summary>
        private void CopyThrough(CommandBuffer cmd, RTHandle source, RTHandle destination)
        {
            Material blit = VisorPostFxHost.BlitMaterial;
            if (blit == null)
            {
                HDUtils.BlitCameraTexture(cmd, source, destination);
                return;
            }

            if (_compositeBlock == null)
                _compositeBlock = new MaterialPropertyBlock();
            _compositeBlock.SetTexture(BlitIds.Source, source.rt);
            _compositeBlock.SetVector(BlitIds.SourceScale, VisorPostFxPass.UvScale(source));
            _compositeBlock.SetVector(BlitIds.Tint, Vector4.one);
            _compositeBlock.SetFloat(BlitIds.Mode, 0f);
            HDUtils.DrawFullScreen(cmd, blit, destination, _compositeBlock, VisorPostFxHost.BlitPass);
        }

        /// <summary>Revive, round end, disconnect: the glare chain goes (with the glare's measurement) and comes back on the next frame that needs it; the terminal ease starts again from the open view.</summary>
        public void Reset()
        {
            ReleaseGlareTargets();
            _loggedRim = null;
            _terminalEase = 0f;
        }

        /// <summary>Teardown 450, before <c>VisorAssets.Unload</c>: the glare chain, both materials and the wear map go; a reinstall resolves again.</summary>
        public void Dispose()
        {
            ReleaseGlareTargets();
            if (_composite != null)
                CoreUtils.Destroy(_composite);
            if (_downsample != null)
                CoreUtils.Destroy(_downsample);
            _composite = null;
            _downsample = null;
            _wear = null;
            _pass = 0;
            _chainBlock = null;
            _compositeBlock = null;
            _resolved = false;
            _active = false;
            _loggedRim = null;
            _terminalEase = 0f;
            _fixedScale = false;
            _readbackFailures = 0;
        }

        /// <summary>
        /// Both shaders and the wear map once, and both materials, or the stage stays off with one Info line naming the
        /// missing shader; a missing wear map only turns the wear off, with one Info line.
        /// </summary>
        private bool MaterialsReady()
        {
            if (_resolved)
                return _composite != null && _downsample != null;

            _resolved = true;
            Shader composite = VisorAssets.GetShader(VisorAssetAddresses.GlassShader);
            Shader downsample = VisorAssets.GetShader(VisorAssetAddresses.DownsampleShader);
            if (composite == null || downsample == null)
            {
                string missing = composite == null ? VisorAssetAddresses.GlassShader : null;
                if (downsample == null)
                    missing = missing == null ? VisorAssetAddresses.DownsampleShader : missing + ", " + VisorAssetAddresses.DownsampleShader;
                VisorPostFxHost.Info("glass stage stays off: " + missing + " unavailable");
                return false;
            }

            _composite = CoreUtils.CreateEngineMaterial(composite);
            _downsample = CoreUtils.CreateEngineMaterial(downsample);
            int pass = _composite.FindPass(PassName);
            _pass = pass >= 0 ? pass : VisorGlassDraws.CompositePass;
            _wear = VisorAssets.GetTexture(VisorAssetAddresses.HelmetWear);
            if (_wear == null)
                VisorPostFxHost.Info("glass stage wear off: " + VisorAssetAddresses.HelmetWear + " unavailable");
            return true;
        }

        /// <summary>The glare chain RTs for a <paramref name="width"/> x <paramref name="height"/> source; reallocated only when the size or format changes.</summary>
        private void EnsureGlareTargets(int width, int height, GraphicsFormat format)
        {
            if (_glareTargets[0] != null && width == _glareWidth && height == _glareHeight && format == _glareFormat)
                return;

            ReleaseGlareTargets();
            for (int i = 0; i < _glareTargets.Length; i++)
            {
                VisorGlassDraws.GlareSize(i, width, height, out int targetWidth, out int targetHeight);
                _glareTargets[i] = Alloc(targetWidth, targetHeight, format, VisorGlassDraws.GlareTargetNames[i]);
                _glareTextures[i] = _glareTargets[i].rt;
            }

            _glareWidth = width;
            _glareHeight = height;
            _glareFormat = format;
            VisorPostFxHost.Info($"glass stage glare rts allocated source={width}x{height} quarter={SizeText(_glareTextures[VisorGlassDraws.Quarter])} "
                + $"streak={SizeText(_glareTextures[VisorGlassDraws.Streak])} veil={SizeText(_glareTextures[VisorGlassDraws.Veil])} "
                + $"wide={SizeText(_glareTextures[VisorGlassDraws.Wide])} format={format}");
        }

        private static RTHandle Alloc(int width, int height, GraphicsFormat format, string name) =>
            RTHandles.Alloc(
                width,
                height,
                colorFormat: format,
                filterMode: FilterMode.Bilinear,
                wrapMode: TextureWrapMode.Clamp,
                dimension: TextureDimension.Tex2D,
                name: name);

        /// <summary>An RT's size as "WxH", for the allocation line.</summary>
        private static string SizeText(RenderTexture texture) => texture.width + "x" + texture.height;

        /// <summary>Releases the glare chain; a readback still on its way is ignored and the glare scale starts again at 1.</summary>
        private void ReleaseGlareTargets()
        {
            if (Release(_glareTargets, _glareTextures))
            {
                _glareWidth = 0;
                _glareHeight = 0;
                _readbackPending = false;
                _readbackGeneration++;
                _nextReadbackFrame = 0;
                _measured = false;
                _glareScale = 1f;
                _loggedBand = -1;
                VisorPostFxHost.Info("glass stage glare rts released");
            }
        }

        /// <summary>
        /// Records a readback of the wide level after its draw, every <see cref="VisorGlareBudget.ReadbackInterval"/>
        /// frames with none on its way. A readback unanswered for <see cref="VisorGlareBudget.ReadbackTimeoutFrames"/>
        /// frames counts as failed.
        /// </summary>
        private void RequestMeasure(CommandBuffer cmd)
        {
            if (_fixedScale)
                return;

            int now = Time.frameCount;
            if (_readbackPending)
            {
                if (now - _pendingFrame <= VisorGlareBudget.ReadbackTimeoutFrames)
                    return;

                _readbackPending = false;
                _readbackGeneration++;
                if (ReadbackFailed())
                    return;
            }

            if (now < _nextReadbackFrame)
                return;

            if (!SystemInfo.supportsAsyncGPUReadback)
            {
                UseFixedScale("no async GPU readback");
                return;
            }

            RenderTexture level = _glareTextures[VisorGlassDraws.Wide];
            cmd.RequestAsyncReadback(level, 0, TextureFormat.RGBAFloat, _onReadback);
            _readbackPending = true;
            _pendingGeneration = _readbackGeneration;
            _pendingFrame = now;
            _pendingWidth = level.width;
            _pendingHeight = level.height;
            _nextReadbackFrame = now + VisorGlareBudget.ReadbackInterval;
        }

        /// <summary>The readback's reply, on the main thread: ignored unless it answers the one on its way for the live chain.</summary>
        private void OnReadback(AsyncGPUReadbackRequest request)
        {
            if (!_readbackPending || _pendingGeneration != _readbackGeneration)
                return;

            _readbackPending = false;
            if (request.hasError)
            {
                ReadbackFailed();
                return;
            }

            if (request.width != _pendingWidth || request.height != _pendingHeight)
                return;

            _readbackFailures = 0;
            _measuredMean = MeanLuma(request.GetData<float>());
            _measured = true;
        }

        /// <summary>Counts a failed readback; at <see cref="VisorGlareBudget.MaxReadbackFailures"/> in a row the scale stays fixed. True when it does.</summary>
        private bool ReadbackFailed()
        {
            if (++_readbackFailures < VisorGlareBudget.MaxReadbackFailures)
                return false;

            UseFixedScale("glare readbacks failed");
            return true;
        }

        private void UseFixedScale(string reason)
        {
            _fixedScale = true;
            VisorPostFxHost.Info(string.Format(CultureInfo.InvariantCulture, "glass stage glare scale fixed={0:F2}: {1}",
                VisorGlareBudget.FallbackScale, reason));
        }

        /// <summary>
        /// Eases the glare scale toward the budget's scale of the last measurement (1 before one), or holds the fallback
        /// scale. Under the Pilot, logs one line on activation, then when <see cref="VisorGlareBudget.LogDue"/> says so.
        /// </summary>
        private void UpdateGlareScale(float deltaTime)
        {
            float target = _fixedScale ? VisorGlareBudget.FallbackScale : _measured ? VisorGlareBudget.Scale(_measuredMean) : 1f;
            _glareScale = _fixedScale ? target : VisorGlareBudget.Ease(_glareScale, target, deltaTime);
            if (!VisorPostFxHost.PilotLines)
                return;

            float now = Time.unscaledTime;
            if (!VisorGlareBudget.LogDue(_glareScale, target, _loggedBand, now - _loggedAt))
                return;

            _loggedBand = VisorGlareBudget.Band(_glareScale);
            _loggedAt = now;
            VisorPostFxHost.Info(string.Format(CultureInfo.InvariantCulture, "glass stage glare scale={0:F2} mean={1:F4} budget={2:F4}",
                _glareScale, _measuredMean, VisorGlareBudget.Budget));
        }

        /// <summary>The mean Rec. 709 luma of RGBA float texels.</summary>
        private static float MeanLuma(NativeArray<float> rgba)
        {
            int texels = rgba.Length / 4;
            if (texels == 0)
                return 0f;

            double sum = 0d;
            for (int i = 0; i < texels; i++)
            {
                int o = i * 4;
                sum += 0.2126d * rgba[o] + 0.7152d * rgba[o + 1] + 0.0722d * rgba[o + 2];
            }

            return (float)(sum / texels);
        }

        /// <summary>Releases the glare chain's RTs; false when it held none.</summary>
        private static bool Release(RTHandle[] targets, RenderTexture[] textures)
        {
            if (targets[0] == null)
                return false;

            for (int i = 0; i < targets.Length; i++)
            {
                if (targets[i] != null)
                    RTHandles.Release(targets[i]);
                targets[i] = null;
                textures[i] = null;
            }

            return true;
        }

        /// <summary>The copy-through blit's property IDs (visor-blit.shader), resolved on first use so the stage's constructor touches no Unity API.</summary>
        private static class BlitIds
        {
            internal static readonly int Source = Shader.PropertyToID("_VisorSource");
            internal static readonly int SourceScale = Shader.PropertyToID("_VisorSourceScale");
            internal static readonly int Tint = Shader.PropertyToID("_VisorTint");
            internal static readonly int Mode = Shader.PropertyToID("_VisorMode");
        }
    }
}
