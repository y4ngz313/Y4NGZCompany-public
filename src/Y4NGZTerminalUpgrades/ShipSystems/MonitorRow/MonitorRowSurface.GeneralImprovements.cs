using System.Collections.Generic;
using System.Text;
using UnityEngine;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Core.Compat;

namespace Y4NGZCompany.ShipSystems.MonitorRow
{
    internal sealed partial class MonitorRowSurface
    {
        private const float GeneralImprovementsRefreshSeconds = 0.10f;

        private readonly List<GeneralImprovementsRibbonSurface> _generalImprovementsSurfaces =
            new List<GeneralImprovementsRibbonSurface>();
        private readonly int _generalImprovementsOwnerToken =
            GeneralImprovementsMonitorPropertyBlock.NextOwnerToken();

        private bool _generalImprovementsMode;
        private bool _generalImprovementsFlightRibbonVisible;
        private float _generalImprovementsRowMin;
        private float _generalImprovementsRowMax;
        private float _nextGeneralImprovementsRefreshAt;
        private int _generalImprovementsLayoutGeneration;
        private string _generalImprovementsTopologySignature = string.Empty;
        private float _generalImprovementsBannerOffset;

        private bool ShouldUseGeneralImprovementsSurface()
        {
            return GeneralImprovementsMonitors.BetterMonitorsActive;
        }

        private bool IsGeneralImprovementsReady
        {
            get
            {
                if (!_generalImprovementsMode || _generalImprovementsSurfaces.Count == 0)
                    return false;
                for (int i = 0; i < _generalImprovementsSurfaces.Count; i++)
                {
                    if (_generalImprovementsSurfaces[i].Renderer == null)
                        return false;
                }
                return GeneralImprovementsRowSpan > 0.0001f;
            }
        }

        private Bounds GeneralImprovementsWorldBounds
        {
            get
            {
                Bounds bounds = new Bounds();
                bool initialized = false;
                for (int i = 0; i < _generalImprovementsSurfaces.Count; i++)
                {
                    MeshRenderer renderer = _generalImprovementsSurfaces[i].Renderer;
                    if (renderer == null) continue;
                    if (!initialized)
                    {
                        bounds = renderer.bounds;
                        initialized = true;
                    }
                    else
                    {
                        bounds.Encapsulate(renderer.bounds);
                    }
                }
                return bounds;
            }
        }

        private float GeneralImprovementsRowSpan =>
            Mathf.Max(0f, _generalImprovementsRowMax - _generalImprovementsRowMin);

        private int GeneralImprovementsLayoutGeneration =>
            _generalImprovementsLayoutGeneration;

        private bool TryBuildGeneralImprovementsPageLayout(out MonitorRowPageLayout layout)
        {
            layout = null;
            if (!IsGeneralImprovementsReady)
                return false;

            int count = _generalImprovementsSurfaces.Count;
            float[] faceMin = new float[count];
            float[] faceMax = new float[count];
            for (int i = 0; i < count; i++)
            {
                GeneralImprovementsMonitorDescriptor descriptor =
                    _generalImprovementsSurfaces[i].Descriptor;
                faceMin[i] = descriptor.MinX - _generalImprovementsRowMin;
                faceMax[i] = descriptor.MaxX - _generalImprovementsRowMin;
            }

            MonitorRowFaceSlot[] slots = MonitorRowRingMath.ComputeFaceSlots(
                0f,
                GeneralImprovementsRowSpan,
                faceMin,
                faceMax,
                MonitorRowStrip.VisibleWidthPixels);
            if (slots.Length == 0)
                return false;

            layout = new MonitorRowPageLayout(slots, MonitorRowStrip.VisibleWidthPixels);
            return true;
        }

        private bool EnsureGeneralImprovementsSurface(
            Texture feedTexture,
            float virtualProjectionLength,
            out string detail)
        {
            detail = "GeneralImprovements ribbon row is unavailable";
            if (!_generalImprovementsMode)
            {
                DestroyVanillaSurfacesForGeneralImprovements();
                _generalImprovementsMode = true;
                _generalImprovementsLayoutGeneration++;
                _nextGeneralImprovementsRefreshAt = 0f;
            }

            _feedTexture = feedTexture;
            bool refresh = !IsGeneralImprovementsReady ||
                Time.unscaledTime >= _nextGeneralImprovementsRefreshAt;
            if (refresh)
            {
                _nextGeneralImprovementsRefreshAt =
                    Time.unscaledTime + GeneralImprovementsRefreshSeconds;
                RefreshGeneralImprovementsTopology();
            }

            if (!IsGeneralImprovementsReady)
                return false;

            _virtualProjectionLength = virtualProjectionLength > 0.001f
                ? Mathf.Max(GeneralImprovementsRowSpan, virtualProjectionLength)
                : GeneralImprovementsRowSpan * MonitorRowStrip.RingWidthPixels /
                  MonitorRowStrip.VisibleWidthPixels;

            if (refresh)
                ApplyGeneralImprovementsActiveBinding();

            detail =
                $"GeneralImprovements row faces={_generalImprovementsSurfaces.Count}, " +
                $"span={GeneralImprovementsRowSpan:0.000}, virtualSpan={_virtualProjectionLength:0.000}";
            return true;
        }

        private void ExitGeneralImprovementsMode()
        {
            if (!_generalImprovementsMode)
                return;

            ReleaseGeneralImprovementsBindings();
            _generalImprovementsSurfaces.Clear();
            _generalImprovementsMode = false;
            _generalImprovementsFlightRibbonVisible = false;
            _generalImprovementsTopologySignature = string.Empty;
            _generalImprovementsRowMin = 0f;
            _generalImprovementsRowMax = 0f;
            _nextGeneralImprovementsRefreshAt = 0f;
            _generalImprovementsLayoutGeneration++;
        }

        private void DestroyVanillaSurfacesForGeneralImprovements()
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
        }

        private void RefreshGeneralImprovementsTopology()
        {
            List<GeneralImprovementsMonitors.ResolvedSurface> resolved =
                GeneralImprovementsMonitors.EnumerateRibbonRow();
            string signature = BuildGeneralImprovementsTopologySignature(resolved);
            bool unchanged = string.Equals(
                signature,
                _generalImprovementsTopologySignature,
                System.StringComparison.Ordinal);
            if (unchanged &&
                (IsGeneralImprovementsReady ||
                 (resolved.Count == 0 && _generalImprovementsSurfaces.Count == 0)))
            {
                return;
            }

            ReleaseGeneralImprovementsBindings();
            _generalImprovementsSurfaces.Clear();
            _generalImprovementsTopologySignature = signature;
            _generalImprovementsRowMin = float.PositiveInfinity;
            _generalImprovementsRowMax = float.NegativeInfinity;

            for (int i = 0; i < resolved.Count; i++)
            {
                GeneralImprovementsMonitors.ResolvedSurface surface = resolved[i];
                if (surface.Renderer == null) continue;
                _generalImprovementsSurfaces.Add(
                    new GeneralImprovementsRibbonSurface(surface));
                _generalImprovementsRowMin =
                    Mathf.Min(_generalImprovementsRowMin, surface.Descriptor.MinX);
                _generalImprovementsRowMax =
                    Mathf.Max(_generalImprovementsRowMax, surface.Descriptor.MaxX);
            }

            if (_generalImprovementsSurfaces.Count == 0)
            {
                _generalImprovementsRowMin = 0f;
                _generalImprovementsRowMax = 0f;
            }

            _generalImprovementsLayoutGeneration++;
            TerminalUpgradesBootstrap.Log?.LogInfo(
                "[LGUShipSystems.MonitorRow] Resolved " +
                $"{_generalImprovementsSurfaces.Count} GeneralImprovements ribbon screen(s).");
        }

        private static string BuildGeneralImprovementsTopologySignature(
            List<GeneralImprovementsMonitors.ResolvedSurface> resolved)
        {
            var signature = new StringBuilder(resolved.Count * 32);
            for (int i = 0; i < resolved.Count; i++)
            {
                GeneralImprovementsMonitors.ResolvedSurface surface = resolved[i];
                signature.Append(surface.ApiIndex).Append(':')
                    .Append(surface.Renderer != null ? surface.Renderer.GetInstanceID() : 0).Append(':')
                    .Append(surface.MaterialIndex).Append(':')
                    .Append(surface.Descriptor.MinX).Append(':')
                    .Append(surface.Descriptor.MaxX).Append('|');
            }
            return signature.ToString();
        }

        private void SetGeneralImprovementsFlightRibbonVisible(bool visible)
        {
            if (!_generalImprovementsMode)
                return;
            if (_generalImprovementsFlightRibbonVisible == visible)
                return;

            _generalImprovementsFlightRibbonVisible = visible;
            ApplyGeneralImprovementsActiveBinding();
        }

        private bool BeginGeneralImprovementsBanner(
            Texture bannerTexture,
            float scaleXOverride,
            out string detail)
        {
            detail = "GeneralImprovements ribbon row is unavailable";
            if (bannerTexture == null || !IsGeneralImprovementsReady || _takeoverActive)
                return false;

            _bannerTexture = bannerTexture;
            _bannerScale = new Vector2(
                scaleXOverride > 0f
                    ? scaleXOverride
                    : _virtualProjectionLength /
                      Mathf.Max(0.001f, GeneralImprovementsRowSpan),
                1f);
            _generalImprovementsBannerOffset = 0f;

            // #610: the GI row is arbitrated exactly like the vanilla one — the
            // arbiter is the answer to "who owns the ticker row" in both modes.
            // Only the snapshot mechanism differs: GI screens are saved and
            // restored by their own renderer-local property blocks, so the
            // surface binding's capture/restore are no-ops here. See
            // MonitorRowSurface.SurfaceBinding.
            if (!TryAcquireRowLease(
                    BannerOwner,
                    Y4NGZCore.Modules.Monitor.MonitorPriority.Banner,
                    new RowContent(false, bannerTexture, _bannerScale),
                    "full-row banner (GeneralImprovements)",
                    out detail))
            {
                _bannerTexture = null;
                return false;
            }

            _bannerActive = true;
            ApplyGeneralImprovementsActiveBinding();
            detail =
                $"priority banner leased {_generalImprovementsSurfaces.Count} GeneralImprovements faces";
            return true;
        }

        private void SetGeneralImprovementsBannerScrollOffset(float uOffset)
        {
            if (!_generalImprovementsMode || !_bannerActive || _takeoverActive)
                return;
            _generalImprovementsBannerOffset = Mathf.Repeat(uOffset, 1f);
            ApplyGeneralImprovementsActiveBinding();
        }

        private void EndGeneralImprovementsBanner()
        {
            if (!_bannerActive)
                return;
            ReleaseRowLease();
            _bannerActive = false;
            _bannerTexture = null;
            _generalImprovementsBannerOffset = 0f;
            ApplyGeneralImprovementsActiveBinding();
        }

        private bool BeginGeneralImprovementsTakeover(Texture takeoverTexture, out string detail)
        {
            detail = "takeover texture is unavailable";
            if (takeoverTexture == null || !IsGeneralImprovementsReady)
                return false;
            if (_bannerActive)
                EndGeneralImprovementsBanner();

            if (!TryAcquireRowLease(
                    TakeoverOwner,
                    Y4NGZCore.Modules.Monitor.MonitorPriority.QuotaTakeover,
                    new RowContent(true, takeoverTexture, UnityEngine.Vector2.one),
                    "external monitor takeover (GeneralImprovements)",
                    out detail))
            {
                return false;
            }

            _takeoverActive = true;
            ReleaseGeneralImprovementsBindings();
            detail = "GeneralImprovements wall delegated to the full-wall property-block lease";
            return true;
        }

        private void EndGeneralImprovementsTakeover()
        {
            if (!_takeoverActive)
                return;
            ReleaseRowLease();
            _takeoverActive = false;
            ApplyGeneralImprovementsActiveBinding();
        }

        private bool OwnsGeneralImprovementsRenderer(MeshRenderer renderer)
        {
            if (renderer == null)
                return false;
            for (int i = 0; i < _generalImprovementsSurfaces.Count; i++)
            {
                GeneralImprovementsRibbonSurface surface =
                    _generalImprovementsSurfaces[i];
                if (surface.Renderer == renderer &&
                    surface.Binding?.StillOwnsRenderer() == true)
                {
                    return true;
                }
            }
            return false;
        }

        private void DestroyGeneralImprovementsRuntime()
        {
            ReleaseGeneralImprovementsBindings();
            _generalImprovementsSurfaces.Clear();
            _generalImprovementsMode = false;
            _generalImprovementsFlightRibbonVisible = false;
            _generalImprovementsTopologySignature = string.Empty;
            _generalImprovementsRowMin = 0f;
            _generalImprovementsRowMax = 0f;
            _nextGeneralImprovementsRefreshAt = 0f;
            _generalImprovementsBannerOffset = 0f;
        }

        private void ApplyGeneralImprovementsActiveBinding()
        {
            if (!_generalImprovementsMode ||
                _takeoverActive ||
                !_powered ||
                !GeneralImprovementsMonitors.MonitorsPoweredOn())
            {
                ReleaseGeneralImprovementsBindings();
                return;
            }

            if (_bannerActive && _bannerTexture != null)
            {
                ApplyGeneralImprovementsTexture(
                    _bannerTexture,
                    _bannerScale.x,
                    _generalImprovementsBannerOffset);
                return;
            }

            if (_generalImprovementsFlightRibbonVisible && _feedTexture != null)
            {
                ApplyGeneralImprovementsTexture(
                    _feedTexture,
                    1f,
                    _feedOffset.x);
                return;
            }

            ReleaseGeneralImprovementsBindings();
        }

        private void ApplyGeneralImprovementsTexture(
            Texture texture,
            float projectionScale,
            float offset)
        {
            if (texture == null)
                return;
            float projectionLength = Mathf.Max(0.001f, _virtualProjectionLength);
            for (int i = 0; i < _generalImprovementsSurfaces.Count; i++)
            {
                GeneralImprovementsRibbonSurface surface =
                    _generalImprovementsSurfaces[i];
                float start =
                    surface.Descriptor.MinX - _generalImprovementsRowMin;
                float width = Mathf.Max(
                    0.0001f,
                    surface.Descriptor.MaxX - surface.Descriptor.MinX);
                surface.EnsureBinding(_generalImprovementsOwnerToken);
                surface.Binding?.Apply(
                    texture,
                    new Vector2(width / projectionLength * projectionScale, 1f),
                    new Vector2(start / projectionLength * projectionScale + offset, 0f));
            }
        }

        private void ReleaseGeneralImprovementsBindings()
        {
            for (int i = 0; i < _generalImprovementsSurfaces.Count; i++)
                _generalImprovementsSurfaces[i].ReleaseBinding();
        }

        private sealed class GeneralImprovementsRibbonSurface
        {
            internal GeneralImprovementsRibbonSurface(
                GeneralImprovementsMonitors.ResolvedSurface surface)
            {
                Renderer = surface.Renderer;
                MaterialIndex = surface.MaterialIndex;
                Descriptor = surface.Descriptor;
            }

            internal MeshRenderer Renderer { get; }
            internal int MaterialIndex { get; }
            internal GeneralImprovementsMonitorDescriptor Descriptor { get; }
            internal GeneralImprovementsMonitorPropertyBlock Binding { get; private set; }

            internal void EnsureBinding(int ownerToken)
            {
                if (Binding?.StillOwnsRenderer() == true)
                    return;
                Binding?.Release();
                Binding = Renderer != null
                    ? new GeneralImprovementsMonitorPropertyBlock(
                        Renderer,
                        MaterialIndex,
                        ownerToken)
                    : null;
            }

            internal void ReleaseBinding()
            {
                Binding?.Release();
                Binding = null;
            }
        }
    }
}
