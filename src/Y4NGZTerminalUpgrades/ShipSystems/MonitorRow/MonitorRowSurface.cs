using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Y4NGZCompany.Bootstrap;
using Y4NGZCore.Modules.Monitor;

namespace Y4NGZCompany.ShipSystems.MonitorRow
{
    /// <summary>
    /// Owns the face-only meshes on the unused small-monitor row. The meshes
    /// survive external takeovers; only their claim and material binding
    /// change, which guarantees exact restoration without touching the bezel.
    ///
    /// <para>#610: who wins the row is no longer decided here. The banner and the
    /// external takeover each take a <see cref="MonitorLease"/> on
    /// <see cref="MonitorSurfaces.MonitorRow"/> at their Core priority, and the
    /// arbiter — not this class — captures the pre-claim material state once, on
    /// the first holder, and writes it back once, on the last. The
    /// <c>Begin/End</c> pairs below are what is left: the row's own bookkeeping
    /// (per-face claim transfer, visibility, feed rebind) around an arbitrated
    /// lease. The <c>MonitorRowClaimant.ExternalTakeover</c> seam the director
    /// drives is unchanged.</para>
    /// </summary>
    internal sealed partial class MonitorRowSurface
    {
        internal const string FeedOwner = "LGUShipSystems:MonitorRow";
        internal const string BannerOwner = "LGUShipSystems:MonitorRow:Banner";
        internal const string TakeoverOwner = "LGUShipSystems:MonitorRow:Takeover";
        internal const string RuntimePrefix = "LGUShipSystems_MonitorRow";

        /// <summary>
        /// What a row lease is holding. The arbiter round-trips it without
        /// looking inside; the binding below is the only thing that reads it.
        /// </summary>
        private readonly struct RowContent
        {
            internal readonly bool IsTakeover;
            internal readonly Texture Texture;
            internal readonly Vector2 Scale;

            internal RowContent(bool isTakeover, Texture texture, Vector2 scale)
            {
                IsTakeover = isTakeover;
                Texture = texture;
                Scale = scale;
            }
        }

        private MonitorLease _rowLease;
        private SurfaceBinding _surfaceBinding;
        private bool _surfaceRegistered;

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
        private Texture _bannerTexture;
        private Vector2 _bannerScale = Vector2.one;
        private bool _takeoverActive;
        private bool _renderersEnabled = true;

        internal MonitorRowSurface(MonitorWallFaceMap faceMap)
        {
            _faceMap = faceMap;
        }

        internal bool UsesGeneralImprovementsMonitors =>
            _generalImprovementsMode || ShouldUseGeneralImprovementsSurface();

        internal bool IsReady =>
            _generalImprovementsMode
                ? IsGeneralImprovementsReady
                : _row != null &&
                  _surfaces.Count > 0 &&
                  _surfaces.Count == _row.Faces.Count &&
                  _faceMap != null &&
                  _faceMapGeneration == _faceMap.Generation;

        internal Bounds WorldBounds
        {
            get
            {
                if (_generalImprovementsMode)
                    return GeneralImprovementsWorldBounds;
                if (_surfaces.Count == 0)
                    return new Bounds();
                Bounds bounds = _surfaces[0].Renderer.bounds;
                for (int i = 1; i < _surfaces.Count; i++)
                    bounds.Encapsulate(_surfaces[i].Renderer.bounds);
                return bounds;
            }
        }

        internal float RowSpan =>
            _generalImprovementsMode
                ? GeneralImprovementsRowSpan
                : _row != null ? _row.ArcSpan : 0f;

        /// <summary>
        /// The virtual projection length row-slice overlay UVs are measured
        /// against. The ceremony ribbon's banner scale is computed from it.
        /// </summary>
        internal float VirtualProjectionLength => _virtualProjectionLength;

        internal int LayoutGeneration =>
            _generalImprovementsMode
                ? GeneralImprovementsLayoutGeneration
                : _faceMapGeneration;

        /// <summary>
        /// Page geometry for the claimed row, measured from real wall position.
        /// Every tile is laid out inside one of these slots, and the pixels
        /// between two slots are exactly the pixels a bezel hides.
        /// </summary>
        internal bool TryBuildPageLayout(out MonitorRowPageLayout layout)
        {
            if (_generalImprovementsMode)
                return TryBuildGeneralImprovementsPageLayout(out layout);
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
            if (UsesGeneralImprovementsMonitors)
                return EnsureGeneralImprovementsSurface(feedTexture, virtualProjectionLength, out detail);
            if (_generalImprovementsMode)
                ExitGeneralImprovementsMode();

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
                EnsureSurfaceRegistered();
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
                MonitorScreenUtil.ApplyTextureToMaterial(material, _feedTexture);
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
            // Publish the row as soon as it exists, not on the first claim: an idle row that
            // reads "no such surface" makes an ownership dump ambiguous between "nobody wants
            // it" and "it never spawned", and those need different fixes.
            EnsureSurfaceRegistered();
            detail = $"row={_row.WallRowNumber}, faces={_surfaces.Count}, arcSpan={_row.ArcSpan:0.000}, projectedSpan={_row.Span:0.000}, virtualSpan={_virtualProjectionLength:0.000}";
            TerminalUpgradesBootstrap.Log.LogInfo("[LGUShipSystems.MonitorRow] Bound target row surface: " + detail + ".");
            return true;
        }

        internal void SetScrollOffset(float uOffset)
        {
            _feedOffset = new Vector2(Mathf.Repeat(uOffset, 1f), 0f);
            if (_takeoverActive || _bannerActive || !IsReady)
                return;
            if (_generalImprovementsMode)
            {
                ApplyGeneralImprovementsActiveBinding();
                return;
            }

            for (int i = 0; i < _surfaces.Count; i++)
                MonitorMaterialBinding.SetTextureTransform(_surfaces[i].Material, Vector2.one, _feedOffset);
        }

        internal void SetPowered(bool powered)
        {
            bool changed = _powered != powered;
            _powered = powered;
            if (_generalImprovementsMode)
            {
                if (changed)
                    ApplyGeneralImprovementsActiveBinding();
                return;
            }
            ApplyVisibility();
        }

        internal void SetFlightRibbonVisible(bool visible)
        {
            SetGeneralImprovementsFlightRibbonVisible(visible);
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
            if (_generalImprovementsMode)
                return BeginGeneralImprovementsBanner(bannerTexture, scaleXOverride, out detail);
            Vector2 scale = new Vector2(
                scaleXOverride > 0f
                    ? scaleXOverride
                    : _virtualProjectionLength / Mathf.Max(0.001f, _row.ArcSpan),
                1f);
            if (_bannerActive)
            {
                // A higher-priority page replacing a live banner reuses the
                // originals captured on entry; recapturing here would save the
                // banner's own binding and make restore a no-op. Updating the
                // lease's content rather than re-acquiring is what keeps that
                // true — and keeps the lease's acquisition sequence, which is
                // the arbiter's tie-break.
                _bannerScale = scale;
                _bannerTexture = bannerTexture;
                MonitorArbiter.UpdateContent(
                    _rowLease, new RowContent(false, bannerTexture, scale));
                detail = "full-row banner replaced in place";
                return true;
            }
            if (!TransferClaims(FeedOwner, BannerOwner, out detail))
                return false;

            if (!TryAcquireRowLease(
                    BannerOwner,
                    MonitorPriority.Banner,
                    new RowContent(false, bannerTexture, scale),
                    "full-row banner",
                    out detail))
            {
                TransferClaims(BannerOwner, FeedOwner, out _);
                return false;
            }

            _bannerTexture = bannerTexture;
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
            if (_generalImprovementsMode)
            {
                SetGeneralImprovementsBannerScrollOffset(uOffset);
                return;
            }

            Vector2 offset = new Vector2(Mathf.Repeat(uOffset, 1f), 0f);
            for (int i = 0; i < _surfaces.Count; i++)
                MonitorMaterialBinding.SetTextureTransform(_surfaces[i].Material, _bannerScale, offset);
        }

        internal void EndBanner()
        {
            if (!_bannerActive)
                return;
            if (_generalImprovementsMode)
            {
                EndGeneralImprovementsBanner();
                return;
            }

            // Releasing is what restores: the arbiter wrote down the pre-banner
            // material state when this lease was granted and puts it back here,
            // once, because the banner is the last holder.
            ReleaseRowLease();
            TransferClaims(BannerOwner, FeedOwner, out _);
            _bannerActive = false;
            _bannerTexture = null;
            ApplyFeedBinding(force: true);
            ApplyVisibility(force: true);
        }

        internal bool BeginTakeover(Texture takeoverTexture, out string detail)
        {
            detail = "takeover texture is unavailable";
            if (takeoverTexture == null || !IsReady)
                return false;
            if (_generalImprovementsMode)
                return BeginGeneralImprovementsTakeover(takeoverTexture, out detail);
            if (_takeoverActive)
            {
                detail = "ticker row takeover already active";
                return true;
            }

            // The banner is ended, not suspended. The arbiter would happily park
            // it and resume it when the takeover releases, but that is not what
            // this row does today: a banner interrupted by a takeover describes a
            // moment that has passed by the time the takeover is over, and the
            // director re-raises a live one on its next tick. Changing that is a
            // presentation decision, not a plumbing one.
            if (_bannerActive)
                EndBanner();
            if (!TransferClaims(FeedOwner, TakeoverOwner, out detail))
                return false;

            if (!TryAcquireRowLease(
                    TakeoverOwner,
                    MonitorPriority.QuotaTakeover,
                    new RowContent(true, takeoverTexture, Vector2.one),
                    "external monitor takeover",
                    out detail))
            {
                TransferClaims(TakeoverOwner, FeedOwner, out _);
                return false;
            }

            _takeoverActive = true;
            ApplyVisibility();
            detail = $"all {_surfaces.Count} ticker faces surrendered with one full takeover frame per face";
            return true;
        }

        internal void UpdateTakeoverTexture(Texture takeoverTexture)
        {
            if (!_takeoverActive || takeoverTexture == null)
                return;
            if (_generalImprovementsMode)
                return;

            MonitorArbiter.UpdateContent(
                _rowLease, new RowContent(true, takeoverTexture, Vector2.one));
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
            if (_generalImprovementsMode)
            {
                EndGeneralImprovementsTakeover();
                return;
            }

            ReleaseRowLease();
            TransferClaims(TakeoverOwner, FeedOwner, out _);
            _takeoverActive = false;
            ApplyFeedBinding(force: true);
            ApplyVisibility(force: true);
        }

        internal bool OwnsRenderer(MeshRenderer renderer)
        {
            if (_generalImprovementsMode)
                return OwnsGeneralImprovementsRenderer(renderer);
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
            // Release before the meshes go: a lease outliving its hardware would
            // leave the arbiter reporting an owner for a row that no longer
            // exists, and would restore a snapshot onto destroyed materials.
            ReleaseRowLease();
            if (_surfaceRegistered)
            {
                MonitorArbiter.UnregisterSurface(MonitorSurfaces.MonitorRow);
                _surfaceRegistered = false;
            }

            DestroyGeneralImprovementsRuntime();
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
            _bannerTexture = null;
            _takeoverActive = false;
        }

        // ── Core surface arbitration ──────────────────────────────────────────

        /// <summary>
        /// Publishes this row to the arbiter, so ownership of it is answerable
        /// from Core rather than by reading two private booleans on this class.
        /// Idempotent, and re-registering is how a mode switch (vanilla row to
        /// General Improvements screens and back) republishes the hardware
        /// metadata without disturbing a live lease.
        /// </summary>
        private void EnsureSurfaceRegistered()
        {
            if (_surfaceRegistered)
                return;

            // One binding instance for the row's whole lifetime. Handing the arbiter a fresh
            // instance would read as "the hardware was replaced", which discards the snapshot
            // of the state a live holder is going to be handed back.
            _surfaceBinding = _surfaceBinding ?? new SurfaceBinding(this);
            if (MonitorArbiter.RegisterSurface(MonitorSurfaces.MonitorRow, _surfaceBinding))
                _surfaceRegistered = true;
        }

        /// <summary>
        /// Takes the row at <paramref name="priority"/>. Returns false — with a
        /// reason in <paramref name="detail"/> — when something stronger holds
        /// it, so the caller can undo its claim transfer.
        ///
        /// <para>A losing request is rejected rather than parked: the row's
        /// callers are the director's per-tick claim resolution, which re-asks
        /// every frame and would otherwise accumulate one suspended lease per
        /// frame behind a takeover.</para>
        /// </summary>
        private bool TryAcquireRowLease(
            string ownerId,
            MonitorPriority priority,
            RowContent content,
            string reason,
            out string detail)
        {
            EnsureSurfaceRegistered();

            // Re-asserting the same claim updates the content in place. Dropping
            // and re-taking the lease would make this owner the last holder for
            // an instant, restoring the pre-claim state and then capturing its
            // own output as the new "original" — the duelling-snapshot bug, one
            // owner at a time.
            if (_rowLease != null &&
                _rowLease.IsActive &&
                string.Equals(_rowLease.OwnerId, ownerId, StringComparison.Ordinal))
            {
                MonitorArbiter.UpdateContent(_rowLease, content);
                detail = null;
                return true;
            }

            ReleaseRowLease();

            _rowLease = MonitorArbiter.Acquire(
                new MonitorLeaseRequest(
                    ownerId,
                    MonitorSurfaces.MonitorRow,
                    priority,
                    content,
                    rejectIfNotWinner: true,
                    reason: reason),
                out MonitorLeaseOutcome outcome);

            if (outcome == MonitorLeaseOutcome.Granted)
            {
                detail = null;
                return true;
            }

            _rowLease = null;
            detail = MonitorArbiter.TryGetOwner(MonitorSurfaces.MonitorRow, out MonitorLease owner)
                ? $"monitor row is held by {owner.OwnerId} at priority {MonitorPriorities.Describe(owner.Priority)}"
                : $"monitor row lease was refused ({outcome})";
            return false;
        }

        private void ReleaseRowLease()
        {
            if (_rowLease == null)
                return;

            MonitorArbiter.Release(_rowLease);
            _rowLease = null;
        }

        /// <summary>
        /// The hardware half of <see cref="MonitorSurfaces.MonitorRow"/>.
        ///
        /// <para>Capture and restore are the per-face
        /// <see cref="MonitorMaterialBinding"/> pair that already guaranteed
        /// byte-for-byte restoration; what changed is who calls them. They used
        /// to be called by whichever of the banner and the takeover happened to
        /// go first, which is precisely the arrangement in which a second claim
        /// captures the first claim's output as the "original". The arbiter
        /// calls them once each, on the first and last holder.</para>
        ///
        /// <para><b>General Improvements mode is deliberately a no-op here.</b>
        /// The GI row is not these meshes: it is a borrowed screen group whose
        /// renderer identities are rebuilt underneath a holder, and its save and
        /// restore are renderer-local property blocks owned by the GI partial.
        /// Capturing materials that this class does not own — and restoring them
        /// after GI has already swapped the group — would write one wall's state
        /// onto another. Ownership is still arbitrated in GI mode; only the
        /// snapshot mechanism differs, because the hardware differs.</para>
        /// </summary>
        private sealed class SurfaceBinding : IMonitorSurfaceBinding
        {
            private readonly MonitorRowSurface _owner;

            internal SurfaceBinding(MonitorRowSurface owner)
            {
                _owner = owner;
            }

            public bool IsAvailable => _owner.IsReady;

            public MonitorSurfaceInfo Info =>
                _owner._generalImprovementsMode
                    ? new MonitorSurfaceInfo(
                        MonitorSurfaces.MonitorRow,
                        MonitorSurfaceBacking.GeneralImprovements,
                        detail: "GI Better Monitors screens standing in for the ticker row")
                    : new MonitorSurfaceInfo(
                        MonitorSurfaces.MonitorRow,
                        MonitorSurfaceBacking.Vanilla,
                        detail: $"{_owner._surfaces.Count} face-only overlay meshes");

            public object CaptureSnapshot()
            {
                if (_owner._generalImprovementsMode)
                    return null;

                for (int i = 0; i < _owner._surfaces.Count; i++)
                    _owner._surfaces[i].Binding.Capture();
                return this;
            }

            public void RestoreSnapshot(object snapshot)
            {
                if (_owner._generalImprovementsMode || snapshot == null)
                    return;

                for (int i = 0; i < _owner._surfaces.Count; i++)
                    _owner._surfaces[i].Binding.Restore();
            }

            public void Apply(MonitorLease lease)
            {
                if (_owner._generalImprovementsMode || !(lease?.Content is RowContent content))
                    return;
                if (content.Texture == null)
                    return;

                if (content.IsTakeover)
                {
                    _owner.ApplyTakeoverTexture(content.Texture);
                    return;
                }

                for (int i = 0; i < _owner._surfaces.Count; i++)
                    _owner._surfaces[i].Binding.Apply(content.Texture, content.Scale, Vector2.zero);
            }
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
                MonitorScreenUtil.ApplyTextureToMaterial(_surfaces[i].Material, _feedTexture);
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
