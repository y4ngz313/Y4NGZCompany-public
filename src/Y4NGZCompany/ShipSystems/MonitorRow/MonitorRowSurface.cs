using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.ShipSystems.Power;

namespace Y4NGZCompany.ShipSystems.MonitorRow
{
    /// <summary>
    /// Owns the face-only meshes on the unused small-monitor row. The meshes
    /// survive external takeovers; only their claim and material binding
    /// change, which guarantees exact restoration without touching the bezel.
    /// </summary>
    internal sealed class MonitorRowSurface
    {
        internal const string FeedOwner = "LGUShipSystems:MonitorRow";
        internal const string BannerOwner = "LGUShipSystems:MonitorRow:Banner";
        internal const string TakeoverOwner = "LGUShipSystems:MonitorRow:Takeover";
        internal const string RuntimePrefix = "LGUShipSystems_MonitorRow";

        private readonly MonitorWallFaceMap _faceMap;
        private readonly List<FaceSurface> _surfaces = new List<FaceSurface>();
        private MonitorWallRow _row;
        private int _faceMapGeneration = -1;
        private Texture _feedTexture;
        private Texture _boundFeedTexture;
        private float _virtualProjectionLength;
        private Vector2 _feedOffset;
        private bool _powered = true;
        private bool _bannerActive;
        private Vector2 _bannerScale = Vector2.one;
        private bool _takeoverActive;
        private bool _renderersEnabled = true;

        internal MonitorRowSurface(MonitorWallFaceMap faceMap)
        {
            _faceMap = faceMap;
        }

        internal bool IsReady =>
            _row != null &&
            _surfaces.Count > 0 &&
            _surfaces.Count == _row.Faces.Count &&
            _faceMap != null &&
            _faceMapGeneration == _faceMap.Generation;

        internal Bounds WorldBounds
        {
            get
            {
                if (_surfaces.Count == 0)
                    return new Bounds();
                Bounds bounds = _surfaces[0].Renderer.bounds;
                for (int i = 1; i < _surfaces.Count; i++)
                    bounds.Encapsulate(_surfaces[i].Renderer.bounds);
                return bounds;
            }
        }

        internal float RowSpan => _row != null ? _row.ArcSpan : 0f;

        /// <summary>
        /// The virtual projection length row-slice overlay UVs are measured
        /// against. The ceremony ribbon's banner scale is computed from it.
        /// </summary>
        internal float VirtualProjectionLength => _virtualProjectionLength;

        internal int LayoutGeneration => _faceMapGeneration;

        /// <summary>
        /// Page geometry for the claimed row, measured from real wall position.
        /// Every tile is laid out inside one of these slots, and the pixels
        /// between two slots are exactly the pixels a bezel hides.
        /// </summary>
        internal bool TryBuildPageLayout(out MonitorRowPageLayout layout)
        {
            layout = null;
            if (!IsReady || _row == null || _row.ArcSpan <= 0.0001f)
                return false;

            // Measured along the row's real surface, not its projection: an
            // angled screen needs page pixels for its full width, and the
            // pixels between two slots are exactly the pixels a bezel hides.
            int count = _row.Faces.Count;
            float[] faceMin = new float[count];
            float[] faceMax = new float[count];
            for (int i = 0; i < count; i++)
            {
                faceMin[i] = _row.Faces[i].ArcMin;
                faceMax[i] = _row.Faces[i].ArcMax;
            }

            MonitorRowFaceSlot[] slots = MonitorRowRingMath.ComputeFaceSlots(
                0f,
                _row.ArcSpan,
                faceMin,
                faceMax,
                MonitorRowStrip.VisibleWidthPixels);
            if (slots.Length == 0)
                return false;

            layout = new MonitorRowPageLayout(slots, MonitorRowStrip.VisibleWidthPixels);
            return true;
        }

        internal bool Ensure(Texture feedTexture, float virtualProjectionLength, out string detail)
        {
            detail = "monitor row surface was not built";
            if (feedTexture == null)
            {
                detail = "ticker strip texture is unavailable";
                return false;
            }
            if (_faceMap == null || !_faceMap.Ensure())
            {
                detail = _faceMap?.InvalidReason ?? "shared face map is unavailable";
                return false;
            }

            if (IsReady)
            {
                _feedTexture = feedTexture;
                _virtualProjectionLength = virtualProjectionLength > 0.001f
                    ? Mathf.Max(_row.ArcSpan, virtualProjectionLength)
                    : _row.ArcSpan * MonitorRowStrip.RingWidthPixels /
                      MonitorRowStrip.VisibleWidthPixels;
                if (!_takeoverActive && !_bannerActive)
                    ApplyFeedBinding();
                ApplyVisibility();
                detail = $"row={_row.WallRowNumber}, existing surfaces reused";
                return true;
            }

            Destroy();
            string owner = _takeoverActive ? TakeoverOwner : FeedOwner;
            if (!_faceMap.TryClaimTickerRow(owner, out _row, out detail))
                return false;

            _feedTexture = feedTexture;
            _virtualProjectionLength = virtualProjectionLength > 0.001f
                ? Mathf.Max(_row.ArcSpan, virtualProjectionLength)
                : _row.ArcSpan * MonitorRowStrip.RingWidthPixels /
                  MonitorRowStrip.VisibleWidthPixels;
            MeshRenderer sourceRenderer = _faceMap.SourceRenderer;
            Material sourceMaterial = _faceMap.SourceMaterial;
            if (sourceRenderer == null || sourceMaterial == null)
            {
                _faceMap.ReleaseTickerRow(owner);
                _row = null;
                detail = "shared BlackScreen renderer or material is unavailable";
                return false;
            }

            for (int i = 0; i < _row.Faces.Count; i++)
            {
                MonitorWallFace face = _row.Faces[i];
                string suffix = (i + 1).ToString();
                Mesh mesh = _faceMap.BuildRowSliceOverlayMesh(
                    face,
                    RuntimePrefix + "Face" + suffix + "Mesh",
                    0f,
                    _virtualProjectionLength);
                if (mesh == null)
                {
                    detail = $"failed to build ticker overlay mesh for {face.Key}";
                    Destroy();
                    return false;
                }

                Material material = new Material(sourceMaterial)
                {
                    name = RuntimePrefix + "Face" + suffix
                };
                ShipPowerDisplay.ApplyTextureToMaterial(material, _feedTexture);
                MonitorMaterialBinding.SetTextureTransform(material, Vector2.one, _feedOffset);

                GameObject root = new GameObject(
                    RuntimePrefix + "Face" + suffix,
                    typeof(MeshFilter),
                    typeof(MeshRenderer));
                root.transform.SetParent(sourceRenderer.transform, false);
                MeshFilter filter = root.GetComponent<MeshFilter>();
                MeshRenderer renderer = root.GetComponent<MeshRenderer>();
                filter.sharedMesh = mesh;
                renderer.sharedMaterial = material;
                renderer.receiveShadows = false;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                SetLayerRecursive(root, sourceRenderer.gameObject.layer);

                _surfaces.Add(new FaceSurface(face, root, renderer, material, mesh));
            }

            _faceMapGeneration = _faceMap.Generation;
            _boundFeedTexture = _feedTexture;
            ApplyVisibility(force: true);
            detail = $"row={_row.WallRowNumber}, faces={_surfaces.Count}, arcSpan={_row.ArcSpan:0.000}, projectedSpan={_row.Span:0.000}, virtualSpan={_virtualProjectionLength:0.000}";
            ShipSystemsBootstrap.Log.LogInfo("[LGUShipSystems.MonitorRow] Bound target row surface: " + detail + ".");
            return true;
        }

        internal void SetScrollOffset(float uOffset)
        {
            _feedOffset = new Vector2(Mathf.Repeat(uOffset, 1f), 0f);
            if (_takeoverActive || _bannerActive || !IsReady)
                return;

            for (int i = 0; i < _surfaces.Count; i++)
                MonitorMaterialBinding.SetTextureTransform(_surfaces[i].Material, Vector2.one, _feedOffset);
        }

        internal void SetPowered(bool powered)
        {
            _powered = powered;
            ApplyVisibility();
        }

        internal bool BeginBanner(Texture bannerTexture, out string detail)
        {
            return BeginBanner(bannerTexture, 0f, out detail);
        }

        /// <summary>
        /// Binds a full-row banner. The default x-scale maps one page across
        /// the whole row; a positive <paramref name="scaleXOverride"/> instead
        /// maps the texture at that scale, which with a wrap-repeat texture and
        /// <see cref="SetBannerScrollOffset"/> is the ceremony marquee.
        /// </summary>
        internal bool BeginBanner(Texture bannerTexture, float scaleXOverride, out string detail)
        {
            detail = "banner texture is unavailable";
            if (bannerTexture == null || !IsReady || _takeoverActive)
                return false;
            Vector2 scale = new Vector2(
                scaleXOverride > 0f
                    ? scaleXOverride
                    : _virtualProjectionLength / Mathf.Max(0.001f, _row.ArcSpan),
                1f);
            if (_bannerActive)
            {
                // A higher-priority page replacing a live banner reuses the
                // originals captured on entry; recapturing here would save the
                // banner's own binding and make restore a no-op.
                _bannerScale = scale;
                for (int i = 0; i < _surfaces.Count; i++)
                    _surfaces[i].Binding.Apply(bannerTexture, scale, Vector2.zero);
                detail = "full-row banner replaced in place";
                return true;
            }
            if (!TransferClaims(FeedOwner, BannerOwner, out detail))
                return false;

            for (int i = 0; i < _surfaces.Count; i++)
            {
                MonitorMaterialBinding binding = _surfaces[i].Binding;
                binding.Capture();
                binding.Apply(bannerTexture, scale, Vector2.zero);
            }
            _bannerActive = true;
            _bannerScale = scale;
            detail = $"priority banner spans all {_surfaces.Count} physical faces";
            return true;
        }

        /// <summary>
        /// Scrolls a live banner binding. A transform write per face and no
        /// render, the same cost class as <see cref="SetScrollOffset"/> — which
        /// deliberately refuses to move while a banner holds the row, so this
        /// is the only way a banner travels.
        /// </summary>
        internal void SetBannerScrollOffset(float uOffset)
        {
            if (!_bannerActive || _takeoverActive || !IsReady)
                return;

            Vector2 offset = new Vector2(Mathf.Repeat(uOffset, 1f), 0f);
            for (int i = 0; i < _surfaces.Count; i++)
                MonitorMaterialBinding.SetTextureTransform(_surfaces[i].Material, _bannerScale, offset);
        }

        internal void EndBanner()
        {
            if (!_bannerActive)
                return;

            for (int i = 0; i < _surfaces.Count; i++)
                _surfaces[i].Binding.Restore();
            TransferClaims(BannerOwner, FeedOwner, out _);
            _bannerActive = false;
            ApplyFeedBinding(force: true);
            ApplyVisibility(force: true);
        }

        internal bool BeginTakeover(Texture takeoverTexture, out string detail)
        {
            detail = "takeover texture is unavailable";
            if (takeoverTexture == null || !IsReady)
                return false;
            if (_takeoverActive)
            {
                detail = "ticker row takeover already active";
                return true;
            }
            if (_bannerActive)
                EndBanner();
            if (!TransferClaims(FeedOwner, TakeoverOwner, out detail))
                return false;

            for (int i = 0; i < _surfaces.Count; i++)
                _surfaces[i].Binding.Capture();
            _takeoverActive = true;
            ApplyTakeoverTexture(takeoverTexture);
            ApplyVisibility();
            detail = $"all {_surfaces.Count} ticker faces surrendered with one full takeover frame per face";
            return true;
        }

        internal void UpdateTakeoverTexture(Texture takeoverTexture)
        {
            if (!_takeoverActive || takeoverTexture == null)
                return;

            ApplyTakeoverTexture(takeoverTexture);
        }

        private void ApplyTakeoverTexture(Texture takeoverTexture)
        {
            for (int i = 0; i < _surfaces.Count; i++)
            {
                FaceSurface surface = _surfaces[i];
                float sliceMin = surface.Face.ArcMin /
                    Mathf.Max(0.001f, _virtualProjectionLength);
                float sliceWidth = surface.Face.ArcWidth /
                    Mathf.Max(0.001f, _virtualProjectionLength);
                float inverseWidth = 1f / Mathf.Max(0.0001f, sliceWidth);
                surface.Binding.Apply(
                    takeoverTexture,
                    new Vector2(inverseWidth, 1f),
                    new Vector2(-sliceMin * inverseWidth, 0f));
            }
        }

        internal void EndTakeover()
        {
            if (!_takeoverActive)
                return;

            for (int i = 0; i < _surfaces.Count; i++)
                _surfaces[i].Binding.Restore();
            TransferClaims(TakeoverOwner, FeedOwner, out _);
            _takeoverActive = false;
            ApplyFeedBinding(force: true);
            ApplyVisibility(force: true);
        }

        internal bool OwnsRenderer(MeshRenderer renderer)
        {
            if (renderer == null)
                return false;
            for (int i = 0; i < _surfaces.Count; i++)
            {
                if (_surfaces[i].Renderer == renderer)
                    return true;
            }
            return false;
        }

        internal void Destroy()
        {
            if (_faceMap != null)
            {
                _faceMap.ReleaseTickerRow(FeedOwner);
                _faceMap.ReleaseTickerRow(BannerOwner);
                _faceMap.ReleaseTickerRow(TakeoverOwner);
            }

            for (int i = 0; i < _surfaces.Count; i++)
                _surfaces[i].Destroy();
            _surfaces.Clear();
            _row = null;
            _faceMapGeneration = -1;
            _boundFeedTexture = null;
            _renderersEnabled = true;
            _bannerActive = false;
            _takeoverActive = false;
        }

        private bool TransferClaims(string fromOwner, string toOwner, out string detail)
        {
            detail = null;
            int transferred = 0;
            for (int i = 0; i < _surfaces.Count; i++)
            {
                MonitorWallFace face = _surfaces[i].Face;
                face.Release(fromOwner);
                if (face.TryClaim(toOwner, out detail))
                {
                    transferred++;
                    continue;
                }

                for (int rollback = 0; rollback < transferred; rollback++)
                {
                    MonitorWallFace restored = _surfaces[rollback].Face;
                    restored.Release(toOwner);
                    restored.TryClaim(fromOwner, out _);
                }
                face.TryClaim(fromOwner, out _);
                return false;
            }
            return true;
        }

        /// <summary>
        /// Rebinding is an event, not a per-frame chore. A held page must cost
        /// nothing, so the texture is only rewritten when it actually changes
        /// or when a higher-priority owner has just released the faces.
        /// </summary>
        private void ApplyFeedBinding(bool force = false)
        {
            if (_feedTexture == null)
                return;
            if (!force && ReferenceEquals(_boundFeedTexture, _feedTexture))
                return;

            for (int i = 0; i < _surfaces.Count; i++)
            {
                ShipPowerDisplay.ApplyTextureToMaterial(_surfaces[i].Material, _feedTexture);
                MonitorMaterialBinding.SetTextureTransform(_surfaces[i].Material, Vector2.one, _feedOffset);
            }
            _boundFeedTexture = _feedTexture;
        }

        private void ApplyVisibility(bool force = false)
        {
            bool enabled = _powered || _takeoverActive;
            if (!force && enabled == _renderersEnabled)
                return;

            _renderersEnabled = enabled;
            for (int i = 0; i < _surfaces.Count; i++)
            {
                if (_surfaces[i].Renderer != null)
                    _surfaces[i].Renderer.enabled = enabled;
            }
        }

        private static void SetLayerRecursive(GameObject root, int layer)
        {
            if (root == null)
                return;
            root.layer = layer;
            for (int i = 0; i < root.transform.childCount; i++)
                SetLayerRecursive(root.transform.GetChild(i).gameObject, layer);
        }

        private sealed class FaceSurface
        {
            internal FaceSurface(
                MonitorWallFace face,
                GameObject root,
                MeshRenderer renderer,
                Material material,
                Mesh mesh)
            {
                Face = face;
                Root = root;
                Renderer = renderer;
                Material = material;
                Mesh = mesh;
                Binding = new MonitorMaterialBinding(material);
            }

            internal MonitorWallFace Face { get; }
            internal GameObject Root { get; }
            internal MeshRenderer Renderer { get; }
            internal Material Material { get; }
            internal Mesh Mesh { get; }
            internal MonitorMaterialBinding Binding { get; }

            internal void Destroy()
            {
                if (Root != null) UnityEngine.Object.Destroy(Root);
                if (Material != null) UnityEngine.Object.Destroy(Material);
                if (Mesh != null) UnityEngine.Object.Destroy(Mesh);
            }
        }
    }
}
