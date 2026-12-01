using System;
using System.Collections.Generic;
using System.Text;
using GameNetcodeStuff;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Y4NGZUI
{
    /// <summary>Where <see cref="VisorFrameInfo.RimMask"/> comes from this frame.</summary>
    internal enum VisorRimSource
    {
        /// <summary>Nothing: black (no silhouette, and the bundle texture or the blit material is missing).</summary>
        None = 0,

        /// <summary>The half-size R8 silhouette of the helmet renderers, red = 1 where the helmet covers the view.</summary>
        Silhouette = 1,

        /// <summary>The shipped <c>helmet/rim-mask</c> texture's alpha, drawn into the same half-size R8 mask's red channel.</summary>
        Texture = 2,
    }

    /// <summary>
    /// #1789 (W5-A, contract §5): the helmet rim mask for the visor post-process. Draws the opaque parts of the renderers
    /// under the local <c>localVisor</c> in white into a half-size R8 RTHandle of the camera's actual size, so stages can
    /// keep the helmet's inner edge clear. Excluded from the silhouette: the subtree of
    /// <c>HUDManager.visorCracksObject</c>, any transform named <c>Plane</c> (vanilla's condensation) or
    /// <c>ScreenHelmetGoop</c> (vanilla's goop, transparent, the cracks' mesh),
    /// and every submesh whose material is missing or renders after <c>RenderQueue.GeometryLast</c> (2500): the
    /// <c>ScavengerHelmet</c>'s <c>HelmetGlassCleaner</c> submesh is transparent glass covering the whole view. The
    /// (renderer, submesh) list is cached once per helmet; each active frame only checks enabled,
    /// <c>forceRenderingOff</c> and <c>activeInHierarchy</c>.
    /// <para>
    /// When <c>HDRP/Unlit</c> or its <c>ForwardOnly</c> pass is unavailable, or no opaque submesh is left, the
    /// shipped rim texture (mask in alpha, dark rubber in RGB) is drawn into the same R8 RTHandle each active frame with
    /// the blit material's alpha view (mode 3), so the mask is always in red whatever the source; black when the
    /// texture or the blit material is missing. The reason is logged once per helmet; <see cref="Source"/> says which
    /// source is live.
    /// </para>
    /// <para>
    /// It also builds the glass field from the mask (<see cref="RenderField"/>): the lip, the reach and the direction
    /// toward the frame every visor composite reads through <c>visor-glass-field.hlsl</c>, in five small RTs it holds
    /// only while Glass Depth is above 0 and a rim source is live.
    /// </para>
    /// </summary>
    internal sealed class VisorRimMaskPass
    {
        private const string SilhouetteShaderName = "HDRP/Unlit";
        private const string SilhouettePassName = "ForwardOnly";
        private const string MaskName = "_VisorRimMask";
        private const string FieldPassName = "VisorGlassField";
        private const string CondensationPlaneName = "Plane";
        private const string HelmetGoopName = "ScreenHelmetGoop";

        private static readonly int UnlitColorId = Shader.PropertyToID("_UnlitColor");
        private static readonly int SurfaceTypeId = Shader.PropertyToID("_SurfaceType");
        private static readonly int CullModeId = Shader.PropertyToID("_CullMode");
        private static readonly int CullModeForwardId = Shader.PropertyToID("_CullModeForward");
        private static readonly int DoubleSidedEnableId = Shader.PropertyToID("_DoubleSidedEnable");

        // Blit shader properties (visor-blit.shader) for the texture fallback.
        private static readonly int BlitSourceId = Shader.PropertyToID("_VisorSource");
        private static readonly int BlitSourceScaleId = Shader.PropertyToID("_VisorSourceScale");
        private static readonly int BlitTintId = Shader.PropertyToID("_VisorTint");
        private static readonly int BlitModeId = Shader.PropertyToID("_VisorMode");
        private const float BlitModeAlphaView = 3f; // out = source.aaa * tint.rgb
        private static readonly Vector4 BlitSourceScale = new Vector4(1f, 1f, 0f, 0f);
        private static readonly Vector4 WhiteTint = new Vector4(1f, 1f, 1f, 1f);

        // The glass field: its chain RTs (VisorGlassDraws.FieldSize), sized for the mask they were built from.
        private readonly RTHandle[] _fieldTargets = new RTHandle[VisorGlassDraws.FieldTargetCount];
        private readonly RenderTexture[] _fieldTextures = new RenderTexture[VisorGlassDraws.FieldTargetCount];
        private int _fieldMaskWidth;
        private int _fieldMaskHeight;
        private bool _fieldResolved;
        private Material _fieldDownsample;
        private Material _field;
        private int _fieldPass;
        private MaterialPropertyBlock _fieldBlock;

        private readonly List<Renderer> _scan = new List<Renderer>(32);
        // One entry per drawn (renderer, submesh): opaque or alpha-tested submeshes only, cached per helmet.
        private readonly List<Renderer> _drawRenderers = new List<Renderer>(8);
        private readonly List<int> _drawSubMeshes = new List<int>(8);

        private bool _cached;
        private Transform _visor;
        private Transform _helmet;
        private RTHandle _mask;
        private Material _silhouette;
        private int _silhouettePass = -1;
        private bool _silhouetteResolved;
        private string _silhouetteFailure;
        private Texture _fallback;
        private MaterialPropertyBlock _fallbackBlock;

        /// <summary>Which rim source the last <see cref="Render"/> used.</summary>
        internal VisorRimSource Source { get; private set; }

        /// <summary>
        /// The rim for this frame of a <paramref name="cameraWidth"/> x <paramref name="cameraHeight"/> camera: the
        /// half-size R8 mask (rim in red) with its clear and draws recorded into <paramref name="cmd"/>, or black. Never null.
        /// </summary>
        internal Texture Render(CommandBuffer cmd, PlayerControllerB local, int cameraWidth, int cameraHeight)
        {
            Transform visor = local != null ? local.localVisor : null;
            Transform helmet = visor != null && visor.childCount > 0 ? visor.GetChild(0) : null;
            if (!_cached || visor != _visor || helmet != _helmet)
                Rebuild(visor, helmet);

            if (Source == VisorRimSource.Silhouette)
            {
                EnsureMask(cameraWidth, cameraHeight);
                CoreUtils.SetRenderTarget(cmd, _mask, ClearFlag.Color, Color.clear);
                for (int i = 0; i < _drawRenderers.Count; i++)
                {
                    Renderer renderer = _drawRenderers[i];
                    if (renderer == null || !renderer.enabled || renderer.forceRenderingOff || !renderer.gameObject.activeInHierarchy)
                        continue;

                    cmd.DrawRenderer(renderer, _silhouette, _drawSubMeshes[i], _silhouettePass);
                }

                return _mask;
            }

            Material blit = VisorPostFxHost.BlitMaterial;
            if (Source != VisorRimSource.Texture || _fallback == null || blit == null)
                return Texture2D.blackTexture;

            EnsureMask(cameraWidth, cameraHeight);
            if (_fallbackBlock == null)
                _fallbackBlock = new MaterialPropertyBlock();
            _fallbackBlock.SetTexture(BlitSourceId, _fallback);
            _fallbackBlock.SetVector(BlitSourceScaleId, BlitSourceScale);
            _fallbackBlock.SetVector(BlitTintId, WhiteTint);
            _fallbackBlock.SetFloat(BlitModeId, BlitModeAlphaView);
            HDUtils.DrawFullScreen(cmd, blit, _mask, _fallbackBlock, VisorPostFxHost.BlitPass);
            return _mask;
        }

        /// <summary>
        /// The glass field for this frame from <paramref name="mask"/>, what <see cref="Render"/> returned, for a frame of
        /// <paramref name="aspect"/>: with Glass Depth <paramref name="depth"/> above 0 and a live rim source, the field
        /// chain (five small draws, <see cref="VisorGlassDraws.DrawField"/>) recorded into <paramref name="cmd"/> and its
        /// RGBA8 field; otherwise black, flat glass, with no draw and the chain released. Never null. Without the
        /// downsample or the field shader it stays black, with one Info line.
        /// </summary>
        internal Texture RenderField(CommandBuffer cmd, Texture mask, float depth, float aspect)
        {
            if (!(depth > 0f) || Source == VisorRimSource.None || mask == null || mask == Texture2D.blackTexture || !FieldMaterialsReady())
            {
                ReleaseField();
                return Texture2D.blackTexture;
            }

            EnsureField(mask.width, mask.height);
            if (_fieldBlock == null)
                _fieldBlock = new MaterialPropertyBlock();
            VisorGlassDraws.DrawField(cmd, _fieldDownsample, VisorFogDraws.DownsamplePass, _field, _fieldPass, mask, _fieldTextures,
                aspect, _fieldBlock);
            return _fieldTextures[VisorGlassDraws.Field];
        }

        /// <summary>
        /// Where the helmet the last <see cref="Render"/> drew sits on <paramref name="camera"/>'s screen, for
        /// <see cref="VisorFrameInfo.HelmetOffsetU"/>, <see cref="VisorFrameInfo.HelmetOffsetV"/> and
        /// <see cref="VisorFrameInfo.HelmetScale"/>. False with identity (0, 0, 1) for any source but the silhouette, or
        /// with no live visor, helmet, rest point or camera.
        /// <para>
        /// The measurement is <see cref="HelmetRig.TryHelmetSpace"/>: the rig's frame takes it after every LateUpdate, once the
        /// helmet rig wrote the visor, and while helmet immersion is off this call takes it from vanilla's pose.
        /// </para>
        /// </summary>
        internal bool TryHelmetSpace(PlayerControllerB local, Camera camera, out float offsetU, out float offsetV, out float scale)
        {
            offsetU = 0f;
            offsetV = 0f;
            scale = 1f;
            Transform rest = local != null ? local.localVisorTargetPoint : null;
            if (Source != VisorRimSource.Silhouette || _visor == null || _helmet == null || rest == null || camera == null)
                return false;

            return HelmetRig.TryHelmetSpace(local, camera, out offsetU, out offsetV, out scale);
        }

        /// <summary>A left lobby: drop the cached helmet so no destroyed renderer is kept; the next active frame rebuilds.</summary>
        internal void ForgetHelmet()
        {
            _cached = false;
            _visor = null;
            _helmet = null;
            _drawRenderers.Clear();
            _drawSubMeshes.Clear();
            _scan.Clear();
        }

        /// <summary>Teardown: releases the mask and the glass field RTHandles and destroys the materials. Idempotent.</summary>
        internal void Release()
        {
            ForgetHelmet();
            if (_mask != null)
            {
                RTHandles.Release(_mask);
                _mask = null;
            }

            ReleaseField();
            if (_silhouette != null)
                CoreUtils.Destroy(_silhouette);
            if (_fieldDownsample != null)
                CoreUtils.Destroy(_fieldDownsample);
            if (_field != null)
                CoreUtils.Destroy(_field);
            _silhouette = null;
            _silhouettePass = -1;
            _silhouetteResolved = false;
            _silhouetteFailure = null;
            _fallback = null;
            _fallbackBlock = null;
            _fieldDownsample = null;
            _field = null;
            _fieldPass = 0;
            _fieldResolved = false;
            _fieldBlock = null;
            Source = VisorRimSource.None;
        }

        private void Rebuild(Transform visor, Transform helmet)
        {
            ForgetHelmet();
            _cached = true;
            _visor = visor;
            _helmet = helmet;
            int drawnRenderers = 0;
            var drawn = new StringBuilder(96);
            var skipped = new StringBuilder(96);
            if (visor != null)
            {
                HUDManager hud = HUDManager.Instance;
                GameObject cracksObject = hud != null ? hud.visorCracksObject : null;
                Transform cracks = cracksObject != null ? cracksObject.transform : null;
                visor.GetComponentsInChildren(true, _scan);
                for (int i = 0; i < _scan.Count; i++)
                {
                    Renderer renderer = _scan[i];
                    if (renderer == null || IsExcluded(renderer.transform, visor, cracks))
                        continue;

                    int subMeshes = SubMeshCount(renderer);
                    if (subMeshes <= 0)
                        continue;

                    Material[] materials = renderer.sharedMaterials;
                    bool any = false;
                    for (int subMesh = 0; subMesh < subMeshes; subMesh++)
                    {
                        Material material = subMesh < materials.Length ? materials[subMesh] : null;
                        bool opaque = material != null && material.renderQueue <= (int)RenderQueue.GeometryLast;
                        StringBuilder names = opaque ? drawn : skipped;
                        names.Append(names.Length == 0 ? "" : ", ").Append(renderer.name).Append(':')
                            .Append(material != null ? material.name : "none#" + subMesh);
                        if (!opaque)
                            continue;

                        _drawRenderers.Add(renderer);
                        _drawSubMeshes.Add(subMesh);
                        any = true;
                    }

                    if (any)
                        drawnRenderers++;
                }

                _scan.Clear();
            }

            string reason = null;
            if (!ResolveSilhouette())
                reason = _silhouetteFailure;
            else if (_drawRenderers.Count == 0)
                reason = visor == null ? "no localVisor" : "no opaque visor submesh";

            if (reason == null)
            {
                Source = VisorRimSource.Silhouette;
                _fallback = null;
            }
            else
            {
                _fallback = VisorAssets.GetTexture(VisorAssetAddresses.HelmetRimMask);
                bool blitLoaded = VisorPostFxHost.BlitMaterial != null;
                Source = _fallback != null && blitLoaded ? VisorRimSource.Texture : VisorRimSource.None;
                if (_fallback == null)
                    reason += "; rim texture missing";
                else if (!blitLoaded)
                    reason += "; blit material missing";
            }

            LogHelmet(visor, drawnRenderers, drawn, skipped, reason);
        }

        private bool ResolveSilhouette()
        {
            if (_silhouetteResolved)
                return _silhouette != null;

            _silhouetteResolved = true;
            Shader shader = Shader.Find(SilhouetteShaderName);
            if (shader == null)
            {
                _silhouetteFailure = $"shader {SilhouetteShaderName} not found";
                return false;
            }

            var material = new Material(shader)
            {
                name = "Y4NGZUI Visor Rim Silhouette",
                hideFlags = HideFlags.HideAndDontSave,
            };
            int pass = material.FindPass(SilhouettePassName);
            if (pass < 0)
            {
                CoreUtils.Destroy(material);
                _silhouetteFailure = $"shader {SilhouetteShaderName} has no {SilhouettePassName} pass";
                return false;
            }

            // Opaque white, both faces: the helmet's inside faces the eye.
            material.SetColor(UnlitColorId, Color.white);
            material.SetFloat(SurfaceTypeId, 0f);
            material.SetFloat(CullModeId, (float)CullMode.Off);
            material.SetFloat(CullModeForwardId, (float)CullMode.Off);
            material.SetFloat(DoubleSidedEnableId, 1f);
            _silhouette = material;
            _silhouettePass = pass;
            return true;
        }

        /// <summary>The R8 mask at half the camera's actual size, reallocated only when that size changes.</summary>
        private void EnsureMask(int cameraWidth, int cameraHeight)
        {
            int width = Math.Max(1, cameraWidth / 2);
            int height = Math.Max(1, cameraHeight / 2);
            RenderTexture rt = _mask != null ? _mask.rt : null;
            if (rt != null && rt.width == width && rt.height == height)
                return;

            if (_mask != null)
                RTHandles.Release(_mask);
            _mask = RTHandles.Alloc(
                width,
                height,
                colorFormat: GraphicsFormat.R8_UNorm,
                filterMode: FilterMode.Bilinear,
                wrapMode: TextureWrapMode.Clamp,
                dimension: TextureDimension.Tex2D,
                name: MaskName);
        }

        /// <summary>Both field shaders once and their materials, or the field stays black with one Info line naming what is missing.</summary>
        private bool FieldMaterialsReady()
        {
            if (_fieldResolved)
                return _field != null && _fieldDownsample != null;

            _fieldResolved = true;
            Shader downsample = VisorAssets.GetShader(VisorAssetAddresses.DownsampleShader);
            Shader field = VisorAssets.GetShader(VisorAssetAddresses.GlassFieldShader);
            if (downsample == null || field == null)
            {
                string missing = field == null ? VisorAssetAddresses.GlassFieldShader : null;
                if (downsample == null)
                    missing = missing == null ? VisorAssetAddresses.DownsampleShader : missing + ", " + VisorAssetAddresses.DownsampleShader;
                VisorPostFxHost.Info("glass field stays flat: " + missing + " unavailable");
                return false;
            }

            _fieldDownsample = CoreUtils.CreateEngineMaterial(downsample);
            _field = CoreUtils.CreateEngineMaterial(field);
            int pass = _field.FindPass(FieldPassName);
            _fieldPass = pass >= 0 ? pass : VisorGlassDraws.FieldPass;
            return true;
        }

        /// <summary>The field chain RTs for a <paramref name="maskWidth"/> x <paramref name="maskHeight"/> mask; reallocated only when its size changes.</summary>
        private void EnsureField(int maskWidth, int maskHeight)
        {
            if (_fieldTargets[0] != null && maskWidth == _fieldMaskWidth && maskHeight == _fieldMaskHeight)
                return;

            ReleaseField();
            GraphicsFormat single = VisorFogDraws.SoftRimFormat();
            for (int i = 0; i < _fieldTargets.Length; i++)
            {
                VisorGlassDraws.FieldSize(i, maskWidth, maskHeight, out int width, out int height);
                _fieldTargets[i] = RTHandles.Alloc(
                    width,
                    height,
                    colorFormat: i == VisorGlassDraws.Field ? GraphicsFormat.R8G8B8A8_UNorm : single,
                    filterMode: FilterMode.Bilinear,
                    wrapMode: TextureWrapMode.Clamp,
                    dimension: TextureDimension.Tex2D,
                    name: VisorGlassDraws.FieldTargetNames[i]);
                _fieldTextures[i] = _fieldTargets[i].rt;
            }

            _fieldMaskWidth = maskWidth;
            _fieldMaskHeight = maskHeight;
            VisorPostFxHost.Info($"glass field rts allocated source={Source} mask={maskWidth}x{maskHeight} "
                + $"capture={SizeText(VisorGlassDraws.FieldCapture)} narrow={SizeText(VisorGlassDraws.FieldNarrow)} "
                + $"coarse={SizeText(VisorGlassDraws.FieldCoarse)} field={SizeText(VisorGlassDraws.Field)} single={single}");
        }

        /// <summary>A field RT's size as "WxH", for the allocation line.</summary>
        private string SizeText(int slot) => _fieldTextures[slot].width + "x" + _fieldTextures[slot].height;

        private void ReleaseField()
        {
            if (_fieldTargets[0] == null)
                return;

            for (int i = 0; i < _fieldTargets.Length; i++)
            {
                if (_fieldTargets[i] != null)
                    RTHandles.Release(_fieldTargets[i]);
                _fieldTargets[i] = null;
                _fieldTextures[i] = null;
            }

            _fieldMaskWidth = 0;
            _fieldMaskHeight = 0;
            VisorPostFxHost.Info("glass field rts released");
        }

        private static bool IsExcluded(Transform node, Transform root, Transform cracks)
        {
            for (Transform current = node; current != null; current = current.parent)
            {
                if (cracks != null && current == cracks)
                    return true;

                string name = current.name;
                if (string.Equals(name, CondensationPlaneName, StringComparison.Ordinal)
                    || string.Equals(name, HelmetGoopName, StringComparison.Ordinal))
                    return true;

                if (current == root)
                    break;
            }

            return false;
        }

        private static int SubMeshCount(Renderer renderer)
        {
            if (renderer is SkinnedMeshRenderer skinned)
                return skinned.sharedMesh != null ? skinned.sharedMesh.subMeshCount : 0;

            if (!(renderer is MeshRenderer))
                return 0;

            MeshFilter filter = renderer.GetComponent<MeshFilter>();
            return filter != null && filter.sharedMesh != null ? filter.sharedMesh.subMeshCount : 0;
        }

        private void LogHelmet(Transform visor, int renderers, StringBuilder drawn, StringBuilder skipped, string reason)
        {
            var line = new StringBuilder(256);
            line.Append("rim source=").Append(Source)
                .Append(" visor=").Append(visor != null ? visor.name : "none")
                .Append(" renderers=").Append(renderers)
                .Append(" drawn=[").Append(drawn).Append(']')
                .Append(" skipped=[").Append(skipped).Append(']');
            if (reason != null)
                line.Append(" reason=").Append(reason);
            VisorPostFxHost.Info(line.ToString());
        }
    }
}
