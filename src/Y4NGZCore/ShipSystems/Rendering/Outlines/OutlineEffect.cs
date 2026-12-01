using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using Y4NGZCore.Diagnostics;

namespace Y4NGZCompany.ShipSystems.Rendering.Outlines
{
    /// <summary>
    /// The stepped halo (<c>docs/CCTV_OPERATIONS.md</c>, "Outline effect"). Every
    /// outlined renderer is drawn into a mask (channel, opacity, and whether the camera sees it there); a two-band
    /// flat halo in Core's palette is then blended in display (sRGB) space onto the camera's own target, only
    /// outside the outlined silhouettes (<see cref="OutlineHaloStyle"/>). The gameplay camera draws through an HDRP
    /// custom pass volume that is disabled while nothing is outlined; a feed or manual-composite owner draws
    /// through <see cref="Composite"/> right after its own render.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Camera))]
    public sealed class OutlineEffect : MonoBehaviour
    {
        private static readonly HashSet<OutlineEffect> Instances = new HashSet<OutlineEffect>();

        /// <summary>Draw only <see cref="Outline"/> markers flagged <see cref="Outline.Highlighted"/>.</summary>
        internal bool HighlightedOnly;

        /// <summary>The name this effect's leases carry; FeedGuard logs it. Set before the lease is taken.</summary>
        internal string LeaseName = "outline";

        /// <summary>
        /// True (default): adopts every <see cref="Outline"/> marker. False: ignores markers completely
        /// and draws only its own target registry (<see cref="SetTarget(Renderer, int, float)"/>).
        /// </summary>
        internal bool DrawsSharedOutlines = true;

        /// <summary>
        /// True: registry targets (<see cref="SetTarget(Renderer, int, float)"/>) whose <see cref="Renderer"/> is
        /// disabled still draw, like highlighted shared markers. False (default): a disabled target renderer is skipped.
        /// </summary>
        internal bool DrawsDisabledTargets;

        /// <summary>
        /// True: the "HDRP custom pass registered" line and the halo trace log at Debug instead of Info; warnings
        /// are unchanged. Set only by <see cref="AttachRegistryHost"/>.
        /// </summary>
        internal bool LogsAtDebug;

        /// <summary>
        /// True: the owner composites (<see cref="Composite"/>) after its own render, whatever the
        /// camera's role. Overlay lease only; never a CustomPass lease or volume.
        /// </summary>
        internal bool ManualComposite;

        /// <summary>
        /// True: <see cref="Composite"/> takes the scene depth from the display
        /// itself, counts a part visible only within <see cref="OutlineHaloStyle.DisplayDepthToleranceMetres"/> (5 mm,
        /// no distance fraction; <see cref="OutlineHaloStyle.DepthTolerance"/>) of that depth, and never draws a hidden
        /// part (hidden factor 0), so a target gets a halo only around what the camera sees, never through a wall, at
        /// any distance. HDRP 14.0.8 copies the resolved scene depth into a non-XR camera's target texture when that
        /// texture has a depth buffer (<c>HDRenderPipeline.SetFinalTarget</c>), so an owner that composites into the
        /// same texture right after <c>camera.Render()</c> finds it there. Fails closed: a display without a bindable
        /// depth buffer draws nothing (<see cref="OutlineCompositeStatus.NoDepth"/>). False (default): the scene depth
        /// is the source camera's target texture when it can be read, a part counts visible within
        /// <see cref="OutlineHaloStyle.HiddenDepthToleranceFraction"/> plus
        /// <see cref="OutlineHaloStyle.HiddenDepthToleranceMetres"/>, and hidden parts draw at
        /// <see cref="OutlineHaloStyle.HiddenAlphaFactor"/>.
        /// </summary>
        internal bool DepthTestAgainstDisplay;

        /// <summary>
        /// Ignored. Kept for Y4NGZShipSystems 1.0.0, which sets it; the band widths come from
        /// <see cref="OutlineHaloStyle.BandRadii"/> of the target height.
        /// </summary>
        internal float LineTexels;

        /// <summary>What the last <see cref="Composite"/> call did; owners log it.</summary>
        internal OutlineCompositeStatus LastCompositeStatus { get; private set; }

        public Camera sourceCamera;

        // Set only while Attach adds the component, so Awake names the lease OnEnable takes.
        private static string _pendingLeaseName;
        private static readonly Predicate<Renderer> IsDestroyedRenderer = renderer => renderer == null;
        // The scene depth when there is none to read: one far-plane texel, so every outlined part counts as visible.
        private static Texture2D _farDepth;

        private const string DepthArrayKeyword = "Y4NGZ_HALO_DEPTH_ARRAY";
        private const int OccupancyPass = 0;
        private const int HaloPass = 1;

        private static readonly int MaskParamsId = Shader.PropertyToID("_Y4NGZHaloMaskParams");
        private static readonly int DepthParamsId = Shader.PropertyToID("_Y4NGZHaloDepthParams");
        private static readonly int SceneDepthId = Shader.PropertyToID("_Y4NGZHaloSceneDepth");
        private static readonly int SceneDepthArrayId = Shader.PropertyToID("_Y4NGZHaloSceneDepthX");
        private static readonly int MaskId = Shader.PropertyToID("_Y4NGZHaloMask");
        private static readonly int OccupancyId = Shader.PropertyToID("_Y4NGZHaloOccupancy");
        private static readonly int SceneId = Shader.PropertyToID("_Y4NGZHaloScene");
        private static readonly int RadiiId = Shader.PropertyToID("_Y4NGZHaloRadii");
        private static readonly int AlphasId = Shader.PropertyToID("_Y4NGZHaloAlphas");
        private static readonly int Color0Id = Shader.PropertyToID("_Y4NGZHaloColor0");
        private static readonly int Color1Id = Shader.PropertyToID("_Y4NGZHaloColor1");
        private static readonly int Color2Id = Shader.PropertyToID("_Y4NGZHaloColor2");

        private readonly LinkedSet<Outline> _outlines = new LinkedSet<Outline>();
        private readonly OutlineTargetSet<Renderer> _targets = new OutlineTargetSet<Renderer>();
        private readonly List<Material> _sharedMaterialBuffer = new List<Material>();

        private Material _maskMaterial;
        private Material _haloMaterial;
        // Allocated on the first outlined frame, recreated only on a size or format change, released on destroy.
        private RenderTexture _mask;
        private RenderTexture _occupancy;
        private RenderTexture _sceneCopy;
        private CommandBuffer _feedCommandBuffer;
        private GameObject _customPassVolumeObject;
        private CustomPassVolume _customPassVolume;
        private Y4NGZHDRPOutlinePass _customPass;
        private CameraRenderLease _renderLease;
        private bool _feedMode;
        private float _nextTraceAt;
        private float _nextHdrpWarningAt;

        internal static void RegisterOutline(Outline outline)
        {
            foreach (OutlineEffect effect in Instances) if (effect != null) effect.AddOutline(outline);
        }

        internal static void UnregisterOutline(Outline outline)
        {
            foreach (OutlineEffect effect in Instances) if (effect != null) effect.RemoveOutline(outline);
        }

        /// <summary>
        /// The effect on <paramref name="camera"/>, added if missing with <paramref name="leaseName"/>
        /// applied in Awake, before OnEnable takes the lease. An existing effect takes the name as-is.
        /// </summary>
        internal static OutlineEffect Attach(Camera camera, string leaseName)
        {
            if (camera == null)
                return null;

            OutlineEffect effect = camera.GetComponent<OutlineEffect>();
            if (effect == null)
            {
                _pendingLeaseName = leaseName;
                try
                {
                    effect = camera.gameObject.AddComponent<OutlineEffect>();
                }
                finally
                {
                    _pendingLeaseName = null;
                }
            }

            effect.LeaseName = leaseName;
            return effect;
        }

        /// <summary>
        /// Adds (or reuses) the effect on <paramref name="camera"/> as a manual-composite owner's
        /// effect: <see cref="ManualComposite"/> on, <see cref="DrawsSharedOutlines"/> off, the
        /// given lease name and source camera. The camera's GameObject is inactive while the effect
        /// is added and configured, so Awake/OnEnable only ever see the manual state.
        /// </summary>
        internal static OutlineEffect AttachManualComposite(Camera camera, string leaseName)
        {
            if (camera == null)
                return null;

            GameObject host = camera.gameObject;
            bool deactivate = host.activeInHierarchy;
            if (deactivate)
                host.SetActive(false);

            try
            {
                OutlineEffect effect = host.GetComponent<OutlineEffect>();
                if (effect == null)
                    effect = host.AddComponent<OutlineEffect>();

                effect.ManualComposite = true;
                effect.DrawsSharedOutlines = false;
                effect.LeaseName = leaseName;
                effect.sourceCamera = camera;
                return effect;
            }
            finally
            {
                if (deactivate)
                    host.SetActive(true);
            }
        }

        /// <summary>
        /// Builds a new hidden child <paramref name="hostName"/> of <paramref name="camera"/> whose registry-only
        /// effect draws on <paramref name="camera"/>'s render: no <see cref="Outline"/> marker, disabled target
        /// renderers drawn, <paramref name="leaseName"/> on the lease, routine lines at Debug. The host is built
        /// inactive, so Awake and OnEnable already see that state; OnEnable then takes the CustomPass lease on
        /// <paramref name="camera"/> and builds the volume, which stays off until a target has an opacity above 0.
        /// The host's own camera stays off with an empty culling mask. A host is never reused; the caller owns and
        /// destroys it. Null without a camera.
        /// </summary>
        internal static OutlineEffect AttachRegistryHost(Camera camera, string hostName, string leaseName)
        {
            if (camera == null)
                return null;

            GameObject host = new GameObject(hostName);
            host.SetActive(false);
            host.transform.SetParent(camera.transform, false);
            Camera hostCamera = host.AddComponent<Camera>();
            hostCamera.enabled = false;
            hostCamera.cullingMask = 0;

            OutlineEffect effect = host.AddComponent<OutlineEffect>();
            effect.LeaseName = leaseName;
            effect.sourceCamera = camera;
            effect.DrawsSharedOutlines = false;
            effect.DrawsDisabledTargets = true;
            effect.LogsAtDebug = true;
            host.SetActive(true);
            return effect;
        }

        private void Awake()
        {
            if (_pendingLeaseName != null)
                LeaseName = _pendingLeaseName;
            Instances.Add(this);
        }

        private void Start()
        {
            ResolveSourceCamera();
            EnsureHdrpCustomPass();
        }

        private void OnEnable()
        {
            if (GraphicsSettings.currentRenderPipeline != null)
            {
                AcquireRenderOwnership();
                EnsureHdrpCustomPass();
            }

            if (!DrawsSharedOutlines)
                return;

            Outline[] outlines = FindObjectsOfType<Outline>();
            for (int i = 0; i < outlines.Length; i++)
            {
                if (outlines[i] != null && !_outlines.Contains(outlines[i]))
                    _outlines.Add(outlines[i]);
            }
        }

        private void OnDisable()
        {
            ReleaseRenderOwnership();
            if (_customPassVolume != null)
                _customPassVolume.enabled = false;
        }

        // After the owners' Update wrote this frame's targets and opacities, before the cameras render.
        private void LateUpdate()
        {
            SyncCustomPassVolume();
        }

        private void OnDestroy()
        {
            Instances.Remove(this);
            ReleaseRenderOwnership();
            if (_customPassVolumeObject != null)
            {
                Destroy(_customPassVolumeObject);
                _customPassVolumeObject = null;
                _customPassVolume = null;
                _customPass = null;
            }

            if (_feedCommandBuffer != null)
            {
                _feedCommandBuffer.Release();
                _feedCommandBuffer = null;
            }

            ReleaseTexture(ref _mask);
            ReleaseTexture(ref _occupancy);
            ReleaseTexture(ref _sceneCopy);
            if (_maskMaterial != null) Destroy(_maskMaterial);
            if (_haloMaterial != null) Destroy(_haloMaterial);
            _maskMaterial = null;
            _haloMaterial = null;
        }

        public void AddOutline(Outline outline)
        {
            if (outline == null || !DrawsSharedOutlines)
                return;

            _outlines.Add(outline);
            EnsureHdrpCustomPass();
        }

        public void RemoveOutline(Outline outline)
        {
            if (outline != null)
                _outlines.Remove(outline);
        }

        /// <summary>
        /// Draws <paramref name="renderer"/> on <paramref name="channel"/> (0 Red, 1 Green, 2 Blue) at full
        /// opacity. Idempotent.
        /// </summary>
        internal void SetTarget(Renderer renderer, int channel)
        {
            _targets.Set(renderer, channel);
        }

        /// <summary>
        /// Draws <paramref name="renderer"/> on <paramref name="channel"/> at <paramref name="opacity"/>, clamped to
        /// 0-1 when drawn; at 0 or below it draws nothing and keeps no custom pass on. A second call updates the
        /// channel and the opacity in place.
        /// </summary>
        internal void SetTarget(Renderer renderer, int channel, float opacity)
        {
            _targets.Set(renderer, channel, opacity);
        }

        /// <summary>Stops drawing <paramref name="renderer"/>; nothing when it is not a target.</summary>
        internal void RemoveTarget(Renderer renderer)
        {
            _targets.Remove(renderer);
        }

        internal void ClearTargets()
        {
            _targets.Clear();
        }

        internal int TargetCount => _targets.Count;

        /// <summary>
        /// Puts Core's palette (<see cref="OutlineHaloStyle.ChannelColor"/>: channel 0 Red, 1 Green, 2 Blue) on the
        /// halo, and nothing else: the palette is the only style the halo has. Every effect draws it anyway; kept
        /// for Y4NGZShipSystems 1.0.0 and the CCTV bridge, which call it.
        /// </summary>
        internal void ApplyFeedStyle()
        {
            ApplyPalette();
        }

        /// <summary>
        /// Re-applies the palette and the band alphas to the halo material, once it exists; the render path applies
        /// them itself. Kept for Y4NGZShipSystems 1.0.0, which calls it.
        /// </summary>
        public void UpdateMaterialsPublicProperties()
        {
            if (_haloMaterial == null)
                return;

            ApplyPalette();
            _haloMaterial.SetVector(AlphasId, BandAlphas());
        }

        private bool HasActiveOutlines()
        {
            if (DrawsSharedOutlines && _outlines.Count > 0)
            {
                foreach (Outline outline in _outlines)
                {
                    if (IsDrawable(outline) && (outline.Renderer.enabled || outline.Highlighted))
                        return true;
                }
            }

            for (int i = 0; i < _targets.Count; i++)
            {
                OutlineTargetSet<Renderer>.Entry entry = _targets[i];
                Renderer renderer = entry.Target;
                if (renderer != null && entry.Opacity > 0f && (renderer.enabled || DrawsDisabledTargets))
                    return true;
            }

            return false;
        }

        private bool IsDrawable(Outline outline)
        {
            return outline != null && outline.enabled && outline.Renderer != null && outline.opacity > 0f &&
                   (!HighlightedOnly || outline.Highlighted);
        }

        /// <summary>
        /// Overlay mode: a CCTV feed (by <see cref="CameraRenderProfile.IsFeed"/>) or an owner that
        /// composites by hand (<see cref="ManualComposite"/>).
        /// </summary>
        private bool UsesOverlay(Camera camera)
        {
            return ManualComposite || CameraRenderProfile.IsFeed(camera);
        }

        /// <summary>
        /// Takes the effect's hold on its camera through Core's <see cref="CameraRenderProfile"/>. A
        /// CCTV feed camera refuses settings leases, and a manual-composite owner composites by hand,
        /// so there the effect is an overlay: an overlay lease the feed guard can see and revoke, no
        /// custom pass, and the halo composited after the owner's render (LethalCCTV's night-vision
        /// bake through <see cref="CompositeFeedOverlay"/>, or the owner through <see cref="Composite"/>).
        /// Any other camera (the gameplay camera) holds its CustomPass frame setting on through a lease that
        /// <see cref="CameraRenderProfile"/> counts with every other effect's lease on that camera, and draws through
        /// a custom pass volume that targets that camera only.
        /// </summary>
        private void AcquireRenderOwnership()
        {
            Camera camera = ResolveSourceCamera();
            if (camera == null)
                return;

            _feedMode = UsesOverlay(camera);
            if (_feedMode)
            {
                if (_customPassVolume != null)
                    _customPassVolume.enabled = false;
                CameraRenderProfile.TryBeginOverlay(camera, LeaseName, out _renderLease);
                return;
            }

            // Refused only on a camera without HDRP camera data (its defaults already run custom
            // passes) or under an opposite-value lease; the pass still registers either way.
            CameraRenderProfile.TryAcquireFrameSetting(camera, FrameSettingsField.CustomPass, true, LeaseName,
                out _renderLease);
        }

        private void ReleaseRenderOwnership()
        {
            if (_renderLease != null)
                _renderLease.Dispose();
            _renderLease = null;
        }

        /// <summary>
        /// Re-takes the hold when the camera's feed classification changed (a slot rebind) or the
        /// lease ended underneath the effect. Allocation-free while the hold is intact. A lease the feed
        /// guard revoked stays refused until the feed's profile is released.
        /// </summary>
        internal void RefreshRenderOwnership()
        {
            if (!isActiveAndEnabled || GraphicsSettings.currentRenderPipeline == null)
                return;

            Camera camera = ResolveSourceCamera();
            if (camera == null)
                return;

            bool feed = UsesOverlay(camera);
            if (feed == _feedMode && _renderLease != null && _renderLease.IsActive)
                return;

            ReleaseRenderOwnership();
            AcquireRenderOwnership();
            EnsureHdrpCustomPass();
        }

        /// <summary>
        /// Called by LethalCCTV's night-vision baker right after it bakes <paramref name="camera"/>'s raw
        /// frame into <paramref name="display"/>: runs <see cref="Composite"/> on every enabled overlay effect whose
        /// source is that camera (a feed can carry the squad-ping effect and the entrance beacon's at once; a disabled
        /// one left on the camera is skipped). True when at least one drew.
        /// </summary>
        internal static bool CompositeFeedOverlay(Camera camera, RenderTexture display)
        {
            if (camera == null || display == null)
                return false;

            bool drawn = false;
            foreach (OutlineEffect effect in Instances)
            {
                if (effect != null && effect.isActiveAndEnabled && effect._feedMode && effect.sourceCamera == camera)
                    drawn |= effect.Composite(display);
            }

            return drawn;
        }

        /// <summary>
        /// Draws the halo onto <paramref name="display"/> with an owned CommandBuffer and the source camera's own
        /// matrices, right after the source camera rendered (and, for a CCTV feed, was baked) into it. The mask is
        /// display-sized; the scene depth is the display with <see cref="DepthTestAgainstDisplay"/>, else the
        /// source camera's target texture when it has a depth buffer of the display's size, else none (every part
        /// visible). Returns before recording anything when disabled, without an active lease, with nothing
        /// outlined, or (with <see cref="DepthTestAgainstDisplay"/>) without a usable depth buffer;
        /// <see cref="LastCompositeStatus"/> says which.
        /// </summary>
        internal bool Composite(RenderTexture display)
        {
            if (display == null)
            {
                LastCompositeStatus = OutlineCompositeStatus.NoResources;
                return false;
            }

            if (!isActiveAndEnabled)
            {
                LastCompositeStatus = OutlineCompositeStatus.Inactive;
                return false;
            }

            if (_renderLease == null || !_renderLease.IsActive)
            {
                LastCompositeStatus = OutlineCompositeStatus.NoLease;
                return false;
            }

            _targets.RemoveAll(IsDestroyedRenderer);
            if (!HasActiveOutlines())
            {
                LastCompositeStatus = OutlineCompositeStatus.NoTargets;
                return false;
            }

            Camera camera = ResolveSourceCamera();
            if (camera == null || !display.IsCreated())
            {
                LastCompositeStatus = OutlineCompositeStatus.NoResources;
                return false;
            }

            RenderTexture sceneDepth = ReadableSceneDepth(DepthTestAgainstDisplay ? display : camera.targetTexture, display);
            // Fail closed. Without the display's depth the turret would draw hidden parts.
            if (DepthTestAgainstDisplay && sceneDepth == null)
            {
                LastCompositeStatus = OutlineCompositeStatus.NoDepth;
                return false;
            }

            int width = display.width;
            int height = display.height;
            if (!EnsureMaterials() || !EnsureTextures(width, height, display.graphicsFormat))
            {
                LastCompositeStatus = OutlineCompositeStatus.NoResources;
                return false;
            }

            if (_feedCommandBuffer == null)
                _feedCommandBuffer = new CommandBuffer { name = "Y4NGZ Outline Halo" };

            CommandBuffer commandBuffer = _feedCommandBuffer;
            commandBuffer.Clear();
            _maskMaterial.DisableKeyword(DepthArrayKeyword);
            if (sceneDepth != null)
                commandBuffer.SetGlobalTexture(SceneDepthId, sceneDepth, RenderTextureSubElement.Depth);
            else
                commandBuffer.SetGlobalTexture(SceneDepthId, FarDepthTexture());

            RecordMask(commandBuffer, camera);
            RecordOccupancyAndSceneCopy(commandBuffer, display, width, height);
            commandBuffer.SetRenderTarget(display);
            commandBuffer.DrawProcedural(Matrix4x4.identity, _haloMaterial, HaloPass, MeshTopology.Triangles, 3);
            Graphics.ExecuteCommandBuffer(commandBuffer);
            TraceComposite(width, height, sceneDepth == null ? "no" : DepthTestAgainstDisplay ? "display" : "camera");
            LastCompositeStatus = OutlineCompositeStatus.Drawn;
            return true;
        }

        /// <summary>
        /// <paramref name="candidate"/> when its depth buffer can stand in for the scene depth of a
        /// <paramref name="display"/>-sized mask: created, single-sample 2D, with a depth buffer, at the display's size.
        /// </summary>
        private static RenderTexture ReadableSceneDepth(RenderTexture candidate, RenderTexture display)
        {
            if (candidate == null || candidate.depth == 0 || !candidate.IsCreated())
                return null;

            if (candidate.dimension != TextureDimension.Tex2D || candidate.antiAliasing > 1)
                return null;

            return candidate.width == display.width && candidate.height == display.height ? candidate : null;
        }

        /// <summary>The HDRP gameplay path: the halo onto the camera colour, the scene depth HDRP's own depth buffer.</summary>
        private void RenderCustomPass(CustomPassContext ctx, Camera camera)
        {
            RTHandle color = ctx.cameraColorBuffer;
            if (color == null || color.rt == null || !EnsureMaterials())
                return;

            int width = Mathf.Max(1, ctx.hdCamera.actualWidth);
            int height = Mathf.Max(1, ctx.hdCamera.actualHeight);
            if (!EnsureTextures(width, height, color.rt.graphicsFormat))
                return;

            CommandBuffer commandBuffer = ctx.cmd;
            RTHandle depth = ctx.cameraDepthBuffer;
            if (depth != null && depth.rt != null && depth.rt.dimension == TextureDimension.Tex2DArray)
            {
                _maskMaterial.EnableKeyword(DepthArrayKeyword);
                commandBuffer.SetGlobalTexture(SceneDepthArrayId, depth);
            }
            else
            {
                _maskMaterial.DisableKeyword(DepthArrayKeyword);
                if (depth != null && depth.rt != null)
                    commandBuffer.SetGlobalTexture(SceneDepthId, depth);
                else
                    commandBuffer.SetGlobalTexture(SceneDepthId, FarDepthTexture());
            }

            RecordMask(commandBuffer, camera);
            RecordOccupancyAndSceneCopy(commandBuffer, color, width, height);
            HDUtils.DrawFullScreen(commandBuffer, _haloMaterial, color, null, HaloPass);
            TraceComposite(width, height, "camera");
        }

        /// <summary>
        /// The mask: every drawable outline on the cleared mask with the source camera's matrices, its own depth
        /// keeping the nearest outlined surface; the mask shader marks each pixel visible or hidden against the
        /// scene depth bound by the caller.
        /// </summary>
        private void RecordMask(CommandBuffer commandBuffer, Camera camera)
        {
            commandBuffer.SetRenderTarget(_mask);
            commandBuffer.ClearRenderTarget(true, true, Color.clear);
            commandBuffer.SetViewProjectionMatrices(camera.worldToCameraMatrix, camera.projectionMatrix);
            commandBuffer.SetGlobalVector(DepthParamsId, EyeDepthParams(camera, DepthTestAgainstDisplay));

            if (DrawsSharedOutlines)
            {
                foreach (Outline outline in _outlines)
                    DrawOutline(commandBuffer, outline);
            }

            for (int i = 0; i < _targets.Count; i++)
            {
                OutlineTargetSet<Renderer>.Entry entry = _targets[i];
                DrawTarget(commandBuffer, entry.Target, entry.Channel, entry.Opacity);
            }
        }

        /// <summary>The occupancy blocks of the mask, then a copy of <paramref name="target"/> the halo pass reads.</summary>
        private void RecordOccupancyAndSceneCopy(CommandBuffer commandBuffer, RenderTargetIdentifier target, int width, int height)
        {
            OutlineHaloStyle.BandRadii(height, out int near, out int far);
            _haloMaterial.SetVector(RadiiId, new Vector4(near, far, 0f, 0f));
            _haloMaterial.SetVector(AlphasId, BandAlphas());
            _haloMaterial.SetTexture(MaskId, _mask);
            _haloMaterial.SetTexture(OccupancyId, _occupancy);
            _haloMaterial.SetTexture(SceneId, _sceneCopy);

            commandBuffer.SetRenderTarget(_occupancy);
            commandBuffer.DrawProcedural(Matrix4x4.identity, _haloMaterial, OccupancyPass, MeshTopology.Triangles, 3);
            commandBuffer.CopyTexture(target, 0, 0, 0, 0, width, height, _sceneCopy, 0, 0, 0, 0);
        }

        /// <summary>(NearAlpha, FarAlpha, hidden factor, 0); the hidden factor is 0 with <see cref="DepthTestAgainstDisplay"/>.</summary>
        private Vector4 BandAlphas()
        {
            float hidden = DepthTestAgainstDisplay ? 0f : OutlineHaloStyle.HiddenAlphaFactor;
            return new Vector4(OutlineHaloStyle.NearAlpha, OutlineHaloStyle.FarAlpha, hidden, 0f);
        }

        /// <summary>
        /// Linear eye depth from a device depth d is 1 / (x * d + y) with these x, y for <paramref name="camera"/>'s
        /// clip planes; z, w are the visibility tolerance <see cref="OutlineHaloStyle.DepthTolerance"/> gives for
        /// <paramref name="depthTestAgainstDisplay"/>. The mask shader counts a fragment visible when
        /// fragEye &lt;= sceneEye * (1 + z) + w.
        /// </summary>
        private static Vector4 EyeDepthParams(Camera camera, bool depthTestAgainstDisplay)
        {
            float n = camera.nearClipPlane;
            float f = camera.farClipPlane;
            float x;
            float y;
            if (SystemInfo.usesReversedZBuffer)
            {
                x = -1f + f / n;
                y = 1f;
            }
            else
            {
                x = 1f - f / n;
                y = f / n;
            }

            OutlineHaloStyle.DepthTolerance(depthTestAgainstDisplay, out float fraction, out float metres);
            return new Vector4(x / f, y / f, fraction, metres);
        }

        private static Texture FarDepthTexture()
        {
            if (_farDepth != null)
                return _farDepth;

            float far = SystemInfo.usesReversedZBuffer ? 0f : 1f;
            _farDepth = new Texture2D(1, 1, TextureFormat.RFloat, false, true)
            {
                name = "Y4NGZ Outline Halo Far Depth",
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            _farDepth.SetPixel(0, 0, new Color(far, far, far, far));
            _farDepth.Apply(false, true);
            return _farDepth;
        }

        private void SyncCustomPassVolume()
        {
            if (_customPassVolume == null)
                return;

            bool live = isActiveAndEnabled && !_feedMode && _customPass != null && HasActiveOutlines();
            if (_customPassVolume.enabled != live)
                _customPassVolume.enabled = live;
        }

        private void EnsureHdrpCustomPass()
        {
            if (GraphicsSettings.currentRenderPipeline == null)
                return;

            Camera camera = ResolveSourceCamera();
            if (camera == null)
                return;

            // An overlay never runs custom passes; its halo is composited after the owner's render.
            if (UsesOverlay(camera))
            {
                if (_customPassVolume != null)
                    _customPassVolume.enabled = false;
                return;
            }

            if (_customPassVolume != null && _customPass != null)
            {
                _customPass.Owner = this;
                _customPassVolume.targetCamera = camera;
                // Off while nothing is outlined, so HDRP schedules no pass; LateUpdate re-enables it.
                _customPassVolume.enabled = isActiveAndEnabled && HasActiveOutlines();
                return;
            }

            if (_customPassVolumeObject == null)
            {
                _customPassVolumeObject = new GameObject("Y4NGZ_OutlineCustomPassVolume")
                {
                    hideFlags = HideFlags.HideAndDontSave
                };
                DontDestroyOnLoad(_customPassVolumeObject);
            }

            _customPassVolume = _customPassVolumeObject.GetComponent<CustomPassVolume>();
            if (_customPassVolume == null)
                _customPassVolume = _customPassVolumeObject.AddComponent<CustomPassVolume>();

            _customPassVolume.isGlobal = true;
            _customPassVolume.priority = 1000f;
            _customPassVolume.injectionPoint = CustomPassInjectionPoint.AfterPostProcess;
            _customPassVolume.targetCamera = camera;
            _customPassVolume.customPasses.Clear();

            CustomPass pass = _customPassVolume.AddPassOfType(typeof(Y4NGZHDRPOutlinePass));
            _customPass = pass as Y4NGZHDRPOutlinePass;
            if (_customPass == null)
            {
                _customPassVolume.enabled = false;
                if (Time.unscaledTime >= _nextHdrpWarningAt)
                {
                    _nextHdrpWarningAt = Time.unscaledTime + 10f;
                    ModuleLog.ShipSystems.LogWarning($"[Outline] {LeaseName} failed to register the HDRP custom pass; its outlines may be invisible.");
                }

                return;
            }

            _customPass.name = "Y4NGZ Outline Halo";
            _customPass.enabled = true;
            _customPass.targetColorBuffer = CustomPass.TargetBuffer.Camera;
            _customPass.targetDepthBuffer = CustomPass.TargetBuffer.Camera;
            _customPass.clearFlags = ClearFlag.None;
            _customPass.Owner = this;
            _customPassVolume.enabled = isActiveAndEnabled && HasActiveOutlines();
            LogRoutine($"[Outline] {LeaseName} HDRP custom pass registered for '{camera.name}'.");
        }

        private void TraceComposite(int width, int height, string sceneDepth)
        {
            if (Time.unscaledTime < _nextTraceAt)
                return;

            _nextTraceAt = Time.unscaledTime + 5f;
            LogRoutine(
                $"[Outline] {LeaseName} {(_feedMode ? "feed overlay" : "HDRP custom pass")} halo over {SharedOutlineCount + _targets.Count} outline renderer(s) at {width}x{height}, {sceneDepth} scene depth.");
        }

        /// <summary>The registration and trace lines: Debug with <see cref="LogsAtDebug"/>, else Info.</summary>
        private void LogRoutine(string message)
        {
            if (LogsAtDebug)
                ModuleLog.ShipSystems.LogDebug(message);
            else
                ModuleLog.ShipSystems.LogInfo(message);
        }

        private int SharedOutlineCount => DrawsSharedOutlines ? _outlines.Count : 0;

        private Camera ResolveSourceCamera()
        {
            if (sourceCamera == null)
                sourceCamera = GetComponent<Camera>() ?? Camera.main;

            return sourceCamera;
        }

        /// <summary>A shared marker: one mask draw per shared-material slot, at its channel and opacity.</summary>
        private void DrawOutline(CommandBuffer commandBuffer, Outline outline)
        {
            if (!IsDrawable(outline))
                return;

            Material[] sharedMaterials = outline.SharedMaterials;
            if (sharedMaterials.Length == 0)
                return;

            commandBuffer.SetGlobalVector(MaskParamsId, MaskParams(outline.color, Mathf.Clamp01(outline.opacity)));
            for (int i = 0; i < sharedMaterials.Length; i++)
                DrawMaskSubmesh(commandBuffer, outline.Renderer, outline.MeshFilter, outline.SkinnedMeshRenderer, outline.SpriteRenderer, i);
        }

        /// <summary>
        /// A registry entry draws like an <see cref="Outline"/> marker on its channel at its opacity: one mask
        /// draw per shared-material slot. Nothing at opacity 0 or below; destroyed renderers are skipped, and
        /// disabled ones unless <see cref="DrawsDisabledTargets"/>.
        /// </summary>
        private void DrawTarget(CommandBuffer commandBuffer, Renderer renderer, int channel, float opacity)
        {
            if (!(opacity > 0f) || renderer == null || (!renderer.enabled && !DrawsDisabledTargets))
                return;

            renderer.GetSharedMaterials(_sharedMaterialBuffer);
            int slots = _sharedMaterialBuffer.Count;
            _sharedMaterialBuffer.Clear();
            if (slots == 0)
                return;

            renderer.TryGetComponent(out MeshFilter meshFilter);
            SkinnedMeshRenderer skinned = renderer as SkinnedMeshRenderer;
            SpriteRenderer sprite = renderer as SpriteRenderer;
            commandBuffer.SetGlobalVector(MaskParamsId, MaskParams(channel, Mathf.Clamp01(opacity)));
            for (int i = 0; i < slots; i++)
                DrawMaskSubmesh(commandBuffer, renderer, meshFilter, skinned, sprite, i);
        }

        /// <summary>The mask writer's per-draw input: channel code (channel + 1) / 4 and opacity. A channel other than 1 or 2 draws as 0.</summary>
        private static Vector4 MaskParams(int channel, float opacity)
        {
            int slot = channel == 1 || channel == 2 ? channel : 0;
            return new Vector4((slot + 1) / 4f, opacity, 0f, 0f);
        }

        private void DrawMaskSubmesh(CommandBuffer commandBuffer, Renderer renderer, MeshFilter meshFilter,
            SkinnedMeshRenderer skinned, SpriteRenderer sprite, int subMesh)
        {
            if (meshFilter != null && meshFilter.sharedMesh != null)
            {
                if (subMesh < meshFilter.sharedMesh.subMeshCount)
                    commandBuffer.DrawRenderer(renderer, _maskMaterial, subMesh, 0);
            }
            else if (skinned != null && skinned.sharedMesh != null)
            {
                if (subMesh < skinned.sharedMesh.subMeshCount)
                    commandBuffer.DrawRenderer(renderer, _maskMaterial, subMesh, 0);
            }
            else if (sprite != null)
            {
                commandBuffer.DrawRenderer(renderer, _maskMaterial, subMesh, 0);
            }
        }

        private bool EnsureMaterials()
        {
            if (_maskMaterial != null && _haloMaterial != null)
                return true;

            Shader mask = OutlineRuntimeAssets.LoadShader(OutlineRuntimeAssets.MaskShaderName);
            Shader halo = OutlineRuntimeAssets.LoadShader(OutlineRuntimeAssets.HaloShaderName);
            if (mask == null || halo == null)
                return false;

            if (_maskMaterial == null)
                _maskMaterial = new Material(mask) { name = "Y4NGZ Outline Halo Mask", hideFlags = HideFlags.HideAndDontSave };
            if (_haloMaterial == null)
            {
                _haloMaterial = new Material(halo) { name = "Y4NGZ Outline Halo", hideFlags = HideFlags.HideAndDontSave };
                ApplyPalette();
            }

            return true;
        }

        private void ApplyPalette()
        {
            if (_haloMaterial == null)
                return;

            _haloMaterial.SetVector(Color0Id, ShaderColor(OutlineHaloStyle.ChannelColor(0)));
            _haloMaterial.SetVector(Color1Id, ShaderColor(OutlineHaloStyle.ChannelColor(1)));
            _haloMaterial.SetVector(Color2Id, ShaderColor(OutlineHaloStyle.ChannelColor(2)));
        }

        // sRGB 0..1 through SetVector; SetColor would linearise it.
        private static Vector4 ShaderColor(IReadOnlyList<byte> srgb)
        {
            return new Vector4(srgb[0] / 255f, srgb[1] / 255f, srgb[2] / 255f, 1f);
        }

        /// <summary>
        /// The mask (ARGB32 with a 32-bit depth of its own), the occupancy blocks (R8) and the scene copy (the
        /// target's format), each recreated only when its size or format changed. False when one cannot be created.
        /// </summary>
        private bool EnsureTextures(int width, int height, GraphicsFormat sceneFormat)
        {
            if (sceneFormat == GraphicsFormat.None)
                return false;

            if (_mask == null || _mask.width != width || _mask.height != height)
            {
                ReleaseTexture(ref _mask);
                // 32-bit depth keeps the nearest surface at camera range; 16 bits merge front and back faces at tens of metres.
                _mask = new RenderTexture(width, height, 32, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear)
                {
                    name = "Y4NGZ Outline Halo Mask",
                    hideFlags = HideFlags.HideAndDontSave,
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp
                };
            }

            int block = OutlineHaloStyle.OccupancyBlockPixels;
            int blocksX = (width + block - 1) / block;
            int blocksY = (height + block - 1) / block;
            if (_occupancy == null || _occupancy.width != blocksX || _occupancy.height != blocksY)
            {
                ReleaseTexture(ref _occupancy);
                _occupancy = new RenderTexture(blocksX, blocksY, 0, RenderTextureFormat.R8, RenderTextureReadWrite.Linear)
                {
                    name = "Y4NGZ Outline Halo Occupancy",
                    hideFlags = HideFlags.HideAndDontSave,
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp
                };
            }

            if (_sceneCopy == null || _sceneCopy.width != width || _sceneCopy.height != height || _sceneCopy.graphicsFormat != sceneFormat)
            {
                ReleaseTexture(ref _sceneCopy);
                _sceneCopy = new RenderTexture(width, height, 0, sceneFormat)
                {
                    name = "Y4NGZ Outline Halo Scene",
                    hideFlags = HideFlags.HideAndDontSave,
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp
                };
            }

            return (_mask.IsCreated() || _mask.Create())
                && (_occupancy.IsCreated() || _occupancy.Create())
                && (_sceneCopy.IsCreated() || _sceneCopy.Create());
        }

        // Release frees the GPU memory; Destroy frees the texture this effect created.
        private static void ReleaseTexture(ref RenderTexture texture)
        {
            if (texture == null)
                return;

            texture.Release();
            Destroy(texture);
            texture = null;
        }

        public sealed class Y4NGZHDRPOutlinePass : CustomPass
        {
            internal OutlineEffect Owner;

#if Y4NGZCOMPANY_CUSTOMPASS_PUBLIC
            public override void Execute(CustomPassContext ctx)
#else
            protected override void Execute(CustomPassContext ctx)
#endif
            {
                OutlineEffect owner = Owner;
                if (owner == null || ctx.cmd == null || ctx.hdCamera == null)
                    return;

                Camera camera = ctx.hdCamera.camera;
                if (camera == null || camera != owner.ResolveSourceCamera())
                    return;

                owner._targets.RemoveAll(IsDestroyedRenderer);
                if (!owner.HasActiveOutlines())
                    return;

                owner.RenderCustomPass(ctx, camera);
            }
        }
    }
}
