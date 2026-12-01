using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Y4NGZUI
{
    /// <summary>
    /// #1789 (W5-A): the visor post-process custom pass, injected at <c>BeforePostProcess</c> on the local player's
    /// gameplay camera by <see cref="VisorPostFxHost"/>. Every other camera passes through untouched. With no stage
    /// active the whole cost is the camera guard, the one-shot probes and one integer compare.
    /// <para>
    /// With stages active it copies the camera colour into <c>_VisorFrame</c> once and runs the active stages in
    /// <see cref="VisorStageChain"/> order, ping-ponging between <c>_VisorFrame</c> and <c>_VisorFrameB</c> (allocated
    /// only while two or more stages are active); the last active stage writes the camera colour buffer, so there is
    /// no copy back. Both frames are fixed-size Texture2D RTHandles at the camera's actual pixel size and format,
    /// reallocated only when either changes, so every stage source has UV scale (1, 1).
    /// </para>
    /// <para>
    /// Why the camera buffer is never a stage source: HDRP allocates camera buffers with
    /// <c>TextureXR.dimension</c>, and <c>TextureXR.useTexArray</c> is true for Direct3D11, Direct3D12, Vulkan,
    /// Metal and the PlayStation APIs (decompiled from the game's <c>Unity.RenderPipelines.Core.Runtime.dll</c>), so
    /// on every platform the game ships for <c>ctx.cameraColorBuffer</c> is a one-slice Texture2DArray. A shader that
    /// declares its source <c>TEXTURE2D</c> (the visor blit shader does) cannot sample it. The copy-in therefore uses
    /// <c>HDUtils.BlitCameraTexture</c>, HDRP's own <c>TEXTURE2D_X</c> blit that also applies the buffer's RTHandle
    /// scale; writing the array buffer as a render target is fine.
    /// </para>
    /// </summary>
    internal sealed class VisorPostFxPass : CustomPass
    {
        private const string FrameName = "_VisorFrame";
        private const string FrameBName = "_VisorFrameB";

        private static readonly Vector4 UnitScale = new Vector4(1f, 1f, 1f, 1f);

        private readonly VisorRimMaskPass _rim = new VisorRimMaskPass();
        private readonly HashSet<int> _executeProbed = new HashSet<int>();
        private readonly HashSet<int> _passThroughProbed = new HashSet<int>();
        private RTHandle _frame;
        private RTHandle _frameB;
        private int _rtProbeWidth = -1;
        private int _rtProbeHeight = -1;
        private bool _effectiveProbed;

        /// <summary>Which rim source the last active frame used.</summary>
        internal VisorRimSource RimSource => _rim.Source;

        /// <summary>
        /// The UV scale to sample <paramref name="handle"/> with (a shader's <c>_VisorSourceScale</c>): the RTHandle
        /// system's <c>rtHandleScale</c> (xy current, zw previous frame) when the handle is scaled to the camera (the
        /// camera's own buffers), else (1, 1, 1, 1). Stage sources (<c>_VisorFrame</c>, <c>_VisorFrameB</c>), the rim
        /// mask and the rain height map are fixed-size, so for them it is always (1, 1, 1, 1).
        /// </summary>
        internal static Vector4 UvScale(RTHandle handle) =>
            handle != null && handle.useScaling ? handle.rtHandleProperties.rtHandleScale : UnitScale;

#if Y4NGZCOMPANY_CUSTOMPASS_PUBLIC
        public override void Execute(CustomPassContext ctx)
#else
        protected override void Execute(CustomPassContext ctx)
#endif
        {
            // (a) Only the local player's gameplay camera; every other camera passes through untouched.
            HDCamera hdCamera = ctx.hdCamera;
            Camera camera = hdCamera != null ? hdCamera.camera : null;
            if (ctx.cmd == null || ctx.cameraColorBuffer == null || !VisorPostFxHost.IsTargetCamera(camera))
            {
                ProbeCamera(_passThroughProbed, "pass-through", camera);
                return;
            }

            // (b) One-shot probes; after their first line each is an integer compare.
            ProbeCamera(_executeProbed, "execute", camera);
            ProbeRenderTarget(ctx, camera);
            ProbeEffectiveFrameSettings(hdCamera);

            // (c) The whole cost while every stage is inactive.
            int activeCount = VisorPostFxHost.ActiveCount;
            if (activeCount == 0)
                return;

            try
            {
                // (d) The frame every stage sees: the Glass Depth and the key light first, then (e) the rim mask, the
                // frame info and the glass field built from the mask, and the glass globals for every composite.
                int width = hdCamera.actualWidth;
                int height = hdCamera.actualHeight;
                VisorGlassState.Update(VisorPostFxHost.LocalPlayer, camera, Time.deltaTime);
                Texture rim = _rim.Render(ctx.cmd, VisorPostFxHost.LocalPlayer, width, height);
                VisorFrameInfo frame = VisorPostFxHost.BuildFrameInfo(camera, width, height, rim, _rim);
                Texture field = _rim.RenderField(ctx.cmd, rim, VisorGlassState.Depth, frame.Aspect);
                VisorGlassState.Apply(ctx.cmd, field, rim, frame.Aspect, VisorHelmetSpaceModel.ClampScale(frame.HelmetScale));

                // (f) Simulation upload and RT upkeep, before any stage reads a frame.
                for (int step = 0; step < activeCount; step++)
                    VisorPostFxHost.ActiveStage(step).Prepare(ctx.cmd, in frame);

                // (g) Copy in once, then ping-pong; the last stage writes the camera.
                GraphicsFormat format = ctx.cameraColorBuffer.rt.graphicsFormat;
                EnsureFrame(ref _frame, width, height, format, FrameName);
                if (VisorStageChain.NeedsSecondFrame(activeCount))
                    EnsureFrame(ref _frameB, width, height, format, FrameBName);
                HDUtils.BlitCameraTexture(ctx.cmd, ctx.cameraColorBuffer, _frame);
                for (int step = 0; step < activeCount; step++)
                {
                    VisorStageChain.Step(step, activeCount, out VisorChainBuffer source, out VisorChainBuffer destination);
                    VisorPostFxHost.ActiveStage(step).Render(ctx, Resolve(source, ctx), Resolve(destination, ctx), in frame);
                }
            }
            catch (Exception e)
            {
                VisorPostFxHost.Fault(e);
            }
        }

        /// <summary>A left lobby: forget the cached helmet renderers.</summary>
        internal void ForgetSession()
        {
            _rim.ForgetHelmet();
        }

        /// <summary>Teardown: releases both frames, the rim mask and the glass field. Idempotent.</summary>
        internal void ReleaseResources()
        {
            Release(ref _frame);
            Release(ref _frameB);
            _rim.Release();
        }

        private RTHandle Resolve(VisorChainBuffer buffer, in CustomPassContext ctx)
        {
            switch (buffer)
            {
                case VisorChainBuffer.Frame:
                    return _frame;
                case VisorChainBuffer.FrameB:
                    return _frameB;
                default:
                    return ctx.cameraColorBuffer;
            }
        }

        private static void EnsureFrame(ref RTHandle handle, int width, int height, GraphicsFormat format, string name)
        {
            RenderTexture rt = handle != null ? handle.rt : null;
            if (rt != null && rt.width == width && rt.height == height && rt.graphicsFormat == format)
                return;

            Release(ref handle);
            handle = RTHandles.Alloc(
                width,
                height,
                colorFormat: format,
                filterMode: FilterMode.Bilinear,
                wrapMode: TextureWrapMode.Clamp,
                dimension: TextureDimension.Tex2D,
                name: name);
        }

        private static void Release(ref RTHandle handle)
        {
            if (handle == null)
                return;

            RTHandles.Release(handle);
            handle = null;
        }

        private static void ProbeCamera(HashSet<int> probed, string kind, Camera camera)
        {
            int id = camera != null ? camera.GetInstanceID() : 0;
            if (probed.Add(id))
                VisorPostFxHost.Info($"{kind} camera={(camera != null ? camera.name : "none")} id={id}");
        }

        private void ProbeRenderTarget(in CustomPassContext ctx, Camera camera)
        {
            HDCamera hdCamera = ctx.hdCamera;
            int width = hdCamera.actualWidth;
            int height = hdCamera.actualHeight;
            if (width == _rtProbeWidth && height == _rtProbeHeight)
                return;

            _rtProbeWidth = width;
            _rtProbeHeight = height;
            RenderTexture target = camera.targetTexture;
            RTHandle colorHandle = ctx.cameraColorBuffer;
            RenderTexture color = colorHandle.rt;
            string targetText = target != null
                ? $"{target.name} {target.width}x{target.height} {target.graphicsFormat}"
                : "none";
            string colorText = color != null
                ? $"{color.width}x{color.height} {color.graphicsFormat} {color.dimension} slices={color.volumeDepth}"
                : "none";
            VisorPostFxHost.Info(
                $"rt camera={camera.name} target={targetText} allowHDR={camera.allowHDR} actual={width}x{height} "
                + $"color={colorText} useScaling={colorHandle.useScaling} "
                + $"rtHandleScale={colorHandle.rtHandleProperties.rtHandleScale.ToString("F4")}");
        }

        private void ProbeEffectiveFrameSettings(HDCamera hdCamera)
        {
            if (_effectiveProbed)
                return;

            _effectiveProbed = true;
            FrameSettings settings = hdCamera.frameSettings;
            VisorPostFxHost.Info(
                $"effective CustomPass={settings.IsEnabled(FrameSettingsField.CustomPass)} "
                + $"CustomPostProcess={settings.IsEnabled(FrameSettingsField.CustomPostProcess)}");
        }
    }
}
