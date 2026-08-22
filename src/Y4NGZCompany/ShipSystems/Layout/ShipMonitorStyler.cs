using System;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.UI;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.ShipSystems.Fuel;
using Y4NGZCompany.ShipSystems.MonitorRow;
using Y4NGZCompany.ShipSystems.Power;
using Y4NGZCompany.ShipSystems.Rendering;

namespace Y4NGZCompany.ShipSystems.Layout
{
    /// <summary>
    /// Replaces the vanilla floating quota/deadline canvas graphics with render
    /// textures placed on the corresponding physical monitor mesh faces.
    /// Vanilla still owns the underlying values; this class only owns presentation.
    /// </summary>
    internal sealed class ShipMonitorStyler
    {
        private const int RenderWidth = 512;
        private const int RenderHeight = 384;
        private const string MonitorCubePath = "Environment/HangarShip/ShipModels2b/MonitorWall/Cube";
        private const string ProfitSurfaceName = "LGUShipSystems_ProfitQuotaPhysicalSurface";
        private const string DeadlineSurfaceName = "LGUShipSystems_DeadlinePhysicalSurface";
        // Internal, not private: the ceremony's camera-monitor binding locates
        // the styled panels by these claims to measure the camera screen's arc
        // slice between them and the fuel face.
        internal const string ProfitFaceOwner = "LGUShipSystems:ProfitQuota";
        internal const string DeadlineFaceOwner = "LGUShipSystems:Deadline";

        private readonly MonitorWallFaceMap _faceMap;
        private MonitorPanel _profitPanel;
        private MonitorPanel _deadlinePanel;
        private Image _profitBackground;
        private Image _deadlineBackground;
        private TextMeshProUGUI _profitSourceText;
        private TextMeshProUGUI _deadlineSourceText;
        private bool _profitBackgroundWasEnabled;
        private bool _deadlineBackgroundWasEnabled;
        private bool _profitTextWasEnabled;
        private bool _deadlineTextWasEnabled;
        private bool _externalTakeoverActive;
        private bool _presentationActive;
        private string _presentationProfitValue = string.Empty;
        private string _presentationDeadlineValue = string.Empty;
        private string _savedProfitHeader;
        private string _savedDeadlineHeader;
        private bool _poweredVisualOff;
        private bool _warnedMissingSurface;
        private string _lastProfitValue = string.Empty;
        private string _lastDeadlineValue = string.Empty;
        private float _nextProbeAt;
        private float _nextContentRefreshAt;
        private bool _flightAccentDirty = true;

        // One-shot: set by a completed Ensure, consumed by the next Tick. The
        // creation-frame render lands in a render texture the HDRP camera has
        // only just resolved into, so it can carry first-frame artifacts even
        // with converged text. Exactly one extra render per Ensure — the
        // per-tick render this system was built to avoid is not reintroduced.
        private bool _renderAgainOnNextTick;

        // The ceremony ribbon that replaces the static presentation values on
        // both panels. The texture is remembered across a takeover so the
        // marquee rebinds when the presentation is still open afterwards.
        private Texture _ribbonTexture;
        private float _ribbonPeriod;
        private float _ribbonOffset;
        private bool _ribbonBound;

        internal ShipMonitorStyler(MonitorWallFaceMap faceMap)
        {
            _faceMap = faceMap;
            ShipFlightState.PhaseChanged += OnFlightPhaseChanged;
        }

        /// <summary>
        /// These two faces carry the same flight-state colour as the row and the
        /// fuel screen. Their border is written once at creation, so a phase
        /// change has to force one repaint and one render.
        /// </summary>
        private void OnFlightPhaseChanged(ShipFlightPhase phase)
        {
            _flightAccentDirty = true;
        }

        internal bool IsReady =>
            _profitPanel != null &&
            _deadlinePanel != null &&
            _profitPanel.Root != null &&
            _deadlinePanel.Root != null &&
            _profitPanel.RenderTexture != null &&
            _deadlinePanel.RenderTexture != null &&
            _profitPanel.SurfaceRenderer != null &&
            _deadlinePanel.SurfaceRenderer != null &&
            _profitBackground != null &&
            _deadlineBackground != null;

        internal void Ensure()
        {
            if (_externalTakeoverActive)
                return;

            StartOfRound sor = StartOfRound.Instance;
            if (sor == null || sor.profitQuotaMonitorBGImage == null || sor.deadlineMonitorBGImage == null)
                return;

            EnsurePanelRig(ref _profitPanel, "ProfitQuota", "PROFIT QUOTA", OffscreenRigSlot.ProfitQuotaPanel);
            EnsurePanelRig(ref _deadlinePanel, "Deadline", "DEADLINE", OffscreenRigSlot.DeadlinePanel);
            BindDisplaySources(sor);
            if (_profitBackground == null || _deadlineBackground == null)
                return;
            EnsurePhysicalSurface(_profitPanel, _profitBackground.rectTransform, ProfitSurfaceName);
            EnsurePhysicalSurface(_deadlinePanel, _deadlineBackground.rectTransform, DeadlineSurfaceName);
            SuppressVanillaSources();
            ApplySurfaceVisibility();
            RefreshContent(force: true);
            UpdateScanBeamPositions();
            RenderPanels();
            _renderAgainOnNextTick = true;
        }

        internal void Tick()
        {
            if (_externalTakeoverActive)
                return;

            if (!IsReady)
            {
                Ensure();
                return;
            }

            // While the ribbon holds the panels their canvases stay quiet: no
            // content refresh, no manual render, no probe that could rebuild a
            // surface under a live binding. Per-frame travel arrives through
            // UpdatePresentationScroll instead. Bound-ness is re-read from the
            // panels themselves so a rebuilt surface rebinds instead of being
            // trusted from a stale flag.
            if (_presentationActive && _ribbonTexture != null)
            {
                _ribbonBound =
                    _profitPanel != null && _profitPanel.RibbonCaptured &&
                    _deadlinePanel != null && _deadlinePanel.RibbonCaptured;
                if (!_ribbonBound)
                    TryBindRibbon();
                if (_ribbonBound)
                    return;
            }

            if (Time.unscaledTime >= _nextProbeAt)
            {
                _nextProbeAt = Time.unscaledTime + 1.5f;
                StartOfRound sor = StartOfRound.Instance;
                ResolveDisplaySources(
                    sor,
                    out Image profitBackground,
                    out Image deadlineBackground,
                    out TextMeshProUGUI profitText,
                    out TextMeshProUGUI deadlineText);
                if (sor == null ||
                    profitBackground != _profitBackground ||
                    deadlineBackground != _deadlineBackground ||
                    profitText != _profitSourceText ||
                    deadlineText != _deadlineSourceText ||
                    _profitPanel.SurfaceRenderer == null ||
                    _deadlinePanel.SurfaceRenderer == null)
                {
                    Ensure();
                    return;
                }
            }

            SuppressVanillaSources();
            ApplySurfaceVisibility();

            // A phase change repaints once and then renders through the same
            // content path below, so it costs one render rather than joining
            // the timer-driven repaints that caused the 2026-07-22 regression.
            bool repaintAccent = _flightAccentDirty;
            if (repaintAccent)
            {
                _flightAccentDirty = false;
                ApplyFlightAccent();
            }

            // Content-change-only rendering: each panel render is a manual HDRP
            // Camera.Render() costing multiple milliseconds, and the timer-
            // driven scan-beam re-render (~8/s across the CRT panels) dragged
            // the ship from ~144fps to ~60 (profiled 2026-07-22). The beams now
            // only advance when a content change triggers a render anyway.
            // The one-shot follow-up render lives here rather than on the
            // controller's Ensure path: the stable-world gate suppresses that
            // path's forced renders entirely, so a flag consumed there would
            // never fire on a settled ship.
            bool renderAgain = _renderAgainOnNextTick;
            _renderAgainOnNextTick = false;
            if (RefreshContent(force: repaintAccent) || renderAgain)
            {
                UpdateScanBeamPositions();
                RenderPanels();
            }
        }

        internal void SetExternalTakeoverActive(bool active)
        {
            if (_externalTakeoverActive == active)
                return;

            _externalTakeoverActive = active;
            if (active)
            {
                // Ribbon first: its restore assumes the panel material still
                // holds the ribbon binding, so it must run before any
                // lower-level teardown. The texture is kept so a presentation
                // still open when the takeover ends rebinds it.
                ReleaseRibbonBindings(resumeContent: false);
                SetSurfaceEnabled(_profitPanel, false);
                SetSurfaceEnabled(_deadlinePanel, false);
                RestoreVanillaSources();
            }
            else
            {
                _nextProbeAt = 0f;
                _nextContentRefreshAt = 0f;
                Ensure();
            }
        }

        /// <summary>
        /// Joins a ship-wide presentation such as the quota reward. The styled
        /// quota and deadline faces stop reporting live values and hold the
        /// broadcast until the scope releases; vanilla values are untouched
        /// underneath and return exactly when it does.
        /// </summary>
        internal void SetPresentationActive(
            bool active,
            string profitHeader,
            string profitValue,
            string deadlineHeader,
            string deadlineValue)
        {
            if (_presentationActive == active)
                return;

            _presentationActive = active;
            if (active)
            {
                _savedProfitHeader = _profitPanel?.HeaderText != null ? _profitPanel.HeaderText.text : null;
                _savedDeadlineHeader = _deadlinePanel?.HeaderText != null ? _deadlinePanel.HeaderText.text : null;
                _presentationProfitValue = profitValue ?? string.Empty;
                _presentationDeadlineValue = deadlineValue ?? string.Empty;
                ApplyPanelHeader(_profitPanel, profitHeader);
                ApplyPanelHeader(_deadlinePanel, deadlineHeader);
            }
            else
            {
                // Ribbon restore precedes the header restore: every binding
                // comes off in the reverse of the order it went on, so the
                // panel material is back on its own render texture before the
                // canvas underneath is touched. The content refresh below
                // resumes the panels, so no extra render is owed here.
                _ribbonTexture = null;
                _ribbonPeriod = 0f;
                ReleaseRibbonBindings(resumeContent: false);
                ApplyPanelHeader(_profitPanel, _savedProfitHeader);
                ApplyPanelHeader(_deadlinePanel, _savedDeadlineHeader);
                _savedProfitHeader = null;
                _savedDeadlineHeader = null;
            }

            if (_externalTakeoverActive || !IsReady)
                return;

            _nextContentRefreshAt = 0f;
            if (!RefreshContent(force: true))
                return;
            UpdateScanBeamPositions();
            RenderPanels();
        }

        private static void ApplyPanelHeader(MonitorPanel panel, string header)
        {
            if (panel?.HeaderText == null || header == null)
                return;
            panel.HeaderText.text = header.ToUpperInvariant();
        }

        /// <summary>
        /// The ceremony's middle-row marquee, replacing the static presentation
        /// values on both panels while it is live. A default ribbon releases
        /// the binding and drops the panels back to the static presentation
        /// header/value content. Meaningful only inside a presentation scope.
        /// </summary>
        internal void SetPresentationRibbon(MonitorRowCeremonyRibbon ribbon)
        {
            if (ribbon.Texture == null)
            {
                _ribbonTexture = null;
                _ribbonPeriod = 0f;
                ReleaseRibbonBindings(resumeContent: true);
                return;
            }

            _ribbonTexture = ribbon.Texture;
            _ribbonPeriod = ribbon.PeriodWorldLength;
            _ribbonOffset = ribbon.Offset;
            if (_externalTakeoverActive)
                return;
            TryBindRibbon();
        }

        /// <summary>
        /// Per-frame marquee travel: two texture-transform writes and no canvas
        /// render. No-ops unless the ribbon actually holds the panels.
        /// </summary>
        internal void UpdatePresentationScroll(float uOffset)
        {
            if (!_ribbonBound || _externalTakeoverActive)
                return;

            _ribbonOffset = uOffset;
            ApplyRibbonTransform(_profitPanel);
            ApplyRibbonTransform(_deadlinePanel);
        }

        /// <summary>
        /// Binds the ribbon on both panel surfaces, or neither: a marquee on
        /// one screen with static text beside it reads as a fault rather than
        /// a broadcast. Panels without surfaces keep the static presentation.
        /// </summary>
        private void TryBindRibbon()
        {
            if (_ribbonTexture == null || !_presentationActive || _externalTakeoverActive)
                return;
            if (_profitPanel?.SurfaceRenderer == null || _profitPanel.SurfaceMaterial == null ||
                _deadlinePanel?.SurfaceRenderer == null || _deadlinePanel.SurfaceMaterial == null)
                return;

            BindRibbonPanel(_profitPanel);
            BindRibbonPanel(_deadlinePanel);
            _ribbonBound = true;
        }

        private void BindRibbonPanel(MonitorPanel panel)
        {
            if (panel.SurfaceBinding == null ||
                !ReferenceEquals(panel.SurfaceBinding.Material, panel.SurfaceMaterial))
            {
                panel.SurfaceBinding = new MonitorMaterialBinding(panel.SurfaceMaterial);
                panel.RibbonCaptured = false;
            }

            // Capture exactly once per binding: recapturing while the ribbon is
            // applied would save the ribbon itself and make restore a no-op.
            if (!panel.RibbonCaptured)
            {
                panel.SurfaceBinding.Capture();
                panel.RibbonCaptured = true;
            }

            ComputeRibbonTransform(panel, out Vector2 scale, out Vector2 offset);
            panel.SurfaceBinding.Apply(_ribbonTexture, scale, offset);
        }

        private void ApplyRibbonTransform(MonitorPanel panel)
        {
            if (panel?.SurfaceMaterial == null || !panel.RibbonCaptured)
                return;

            ComputeRibbonTransform(panel, out Vector2 scale, out Vector2 offset);
            MonitorMaterialBinding.SetTextureTransform(panel.SurfaceMaterial, scale, offset);
        }

        /// <summary>
        /// A panel that knows its claimed face samples exactly its arc slice of
        /// the shared ribbon, so the marquee runs on toward the interior-camera
        /// monitor and the fuel face without a step. The period is the panel's
        /// own row arc span, not the published tile period: the published value
        /// is measured at the ticker row's density and is shorter than this
        /// row, so the far end of the row would wrap onto a second copy of the
        /// tile and duplicate the first panel's window. Without arc data the
        /// tile fills the face and scrolls, which still reads as the same
        /// marquee.
        /// </summary>
        private void ComputeRibbonTransform(MonitorPanel panel, out Vector2 scale, out Vector2 offset)
        {
            if (panel.Face != null && _ribbonPeriod > 0.0001f)
            {
                MonitorRowCeremonyMath.ComputeRibbonFaceTransform(
                    panel.Face.ArcMin,
                    panel.Face.ArcWidth,
                    CeremonyCameraMonitorBinding.ResolveRowPeriod(panel.Face, _ribbonPeriod),
                    _ribbonOffset,
                    out float scaleX,
                    out float offsetX);
                scale = new Vector2(scaleX, 1f);
                offset = new Vector2(offsetX, 0f);
                return;
            }

            scale = Vector2.one;
            offset = new Vector2(_ribbonOffset, 0f);
        }

        /// <summary>
        /// Restores both panel bindings exactly once each. When
        /// <paramref name="resumeContent"/> is set the panels repaint and
        /// render their own content again; release paths whose callers already
        /// own a refresh pass keep it false.
        /// </summary>
        private void ReleaseRibbonBindings(bool resumeContent)
        {
            bool wasBound = _ribbonBound;
            _ribbonBound = false;
            RestoreRibbonPanel(_profitPanel);
            RestoreRibbonPanel(_deadlinePanel);
            if (!wasBound || !resumeContent || _externalTakeoverActive || !IsReady)
                return;

            _nextContentRefreshAt = 0f;
            if (!RefreshContent(force: true))
                return;
            UpdateScanBeamPositions();
            RenderPanels();
        }

        private static void RestoreRibbonPanel(MonitorPanel panel)
        {
            if (panel == null || !panel.RibbonCaptured)
                return;

            panel.RibbonCaptured = false;
            panel.SurfaceBinding?.Restore();
        }

        internal void SetPoweredVisual(bool powered)
        {
            bool off = !powered;
            if (_poweredVisualOff == off)
                return;

            _poweredVisualOff = off;
            ApplySurfaceVisibility();
            if (!off)
            {
                _nextContentRefreshAt = 0f;
            }
        }

        internal void Destroy()
        {
            ShipFlightState.PhaseChanged -= OnFlightPhaseChanged;
            _ribbonTexture = null;
            ReleaseRibbonBindings(resumeContent: false);
            RestoreVanillaSources();
            ReleaseSurfaceClaim(_profitPanel);
            ReleaseSurfaceClaim(_deadlinePanel);
            _profitPanel?.Destroy();
            _deadlinePanel?.Destroy();
            _profitPanel = null;
            _deadlinePanel = null;
            _profitBackground = null;
            _deadlineBackground = null;
            _profitSourceText = null;
            _deadlineSourceText = null;
        }

        private void BindDisplaySources(StartOfRound sor)
        {
            ResolveDisplaySources(
                sor,
                out Image profitBackground,
                out Image deadlineBackground,
                out TextMeshProUGUI profitText,
                out TextMeshProUGUI deadlineText);
            if (_profitBackground == profitBackground &&
                _deadlineBackground == deadlineBackground &&
                _profitSourceText == profitText &&
                _deadlineSourceText == deadlineText)
                return;

            RestoreVanillaSources();
            _profitPanel?.DestroySurface();
            _deadlinePanel?.DestroySurface();

            _profitBackground = profitBackground;
            _deadlineBackground = deadlineBackground;
            _profitSourceText = profitText;
            _deadlineSourceText = deadlineText;
            _profitBackgroundWasEnabled = profitBackground != null && profitBackground.enabled;
            _deadlineBackgroundWasEnabled = deadlineBackground != null && deadlineBackground.enabled;
            _profitTextWasEnabled = profitText != null && profitText.enabled;
            _deadlineTextWasEnabled = deadlineText != null && deadlineText.enabled;

            bool usingClonedSources = sor != null &&
                (profitBackground != sor.profitQuotaMonitorBGImage || deadlineBackground != sor.deadlineMonitorBGImage);
            ShipSystemsBootstrap.Log.LogInfo(usingClonedSources
                ? $"[LGUShipSystems] Quota/deadline display bound to visible monitor clones '{profitBackground?.name}' and '{deadlineBackground?.name}'."
                : "[LGUShipSystems] Quota/deadline display bound to vanilla monitor sources.");
        }

        internal static void ResolveDisplaySources(
            StartOfRound sor,
            out Image profitBackground,
            out Image deadlineBackground,
            out TextMeshProUGUI profitText,
            out TextMeshProUGUI deadlineText)
        {
            profitBackground = sor != null ? sor.profitQuotaMonitorBGImage : null;
            deadlineBackground = sor != null ? sor.deadlineMonitorBGImage : null;
            profitText = sor != null ? sor.profitQuotaMonitorText : null;
            deadlineText = sor != null ? sor.deadlineMonitorText : null;
            Transform container = profitBackground != null ? profitBackground.transform.parent : null;
            if (container == null)
                return;

            profitBackground = FindVisibleMonitorClone(container, "ProfitQuotaBG", profitBackground);
            deadlineBackground = FindVisibleMonitorClone(container, "DeadlineBG", deadlineBackground);
            profitText = FindVisibleMonitorClone(container, "ProfitQuotaText", profitText);
            deadlineText = FindVisibleMonitorClone(container, "DeadlineText", deadlineText);
        }

        private static T FindVisibleMonitorClone<T>(Transform root, string namePrefix, T fallback)
            where T : Behaviour
        {
            if (root == null)
                return fallback;

            T best = null;
            int bestScore = int.MinValue;
            T[] candidates = root.GetComponentsInChildren<T>(true);
            for (int i = 0; i < candidates.Length; i++)
            {
                T candidate = candidates[i];
                if (candidate == null || candidate == fallback ||
                    !candidate.name.StartsWith(namePrefix, StringComparison.OrdinalIgnoreCase))
                    continue;

                int score = 0;
                if (candidate.gameObject.activeInHierarchy) score += 4;
                if (candidate.gameObject.activeSelf) score += 2;
                if (candidate.enabled) score += 1;
                if (score > bestScore)
                {
                    best = candidate;
                    bestScore = score;
                }
            }

            return best != null ? best : fallback;
        }

        private void SuppressVanillaSources()
        {
            if (_externalTakeoverActive)
                return;

            bool profitHasSurface = _poweredVisualOff || _profitPanel?.SurfaceRenderer != null;
            bool deadlineHasSurface = _poweredVisualOff || _deadlinePanel?.SurfaceRenderer != null;
            if (_profitBackground != null) _profitBackground.enabled = profitHasSurface ? false : _profitBackgroundWasEnabled;
            if (_deadlineBackground != null) _deadlineBackground.enabled = deadlineHasSurface ? false : _deadlineBackgroundWasEnabled;
            if (_profitSourceText != null) _profitSourceText.enabled = profitHasSurface ? false : _profitTextWasEnabled;
            if (_deadlineSourceText != null) _deadlineSourceText.enabled = deadlineHasSurface ? false : _deadlineTextWasEnabled;
        }

        private void RestoreVanillaSources()
        {
            if (_profitBackground != null) _profitBackground.enabled = _profitBackgroundWasEnabled;
            if (_deadlineBackground != null) _deadlineBackground.enabled = _deadlineBackgroundWasEnabled;
            if (_profitSourceText != null) _profitSourceText.enabled = _profitTextWasEnabled;
            if (_deadlineSourceText != null) _deadlineSourceText.enabled = _deadlineTextWasEnabled;
        }

        private void EnsurePhysicalSurface(MonitorPanel panel, RectTransform targetRt, string surfaceName)
        {
            if (panel == null || targetRt == null || panel.RenderTexture == null || _poweredVisualOff)
                return;

            string owner = string.Equals(surfaceName, ProfitSurfaceName, StringComparison.Ordinal)
                ? ProfitFaceOwner
                : DeadlineFaceOwner;
            if (panel.SurfaceRenderer != null &&
                panel.SourceRect == targetRt &&
                panel.FaceMapGeneration == _faceMap?.Generation &&
                panel.Face != null &&
                panel.Face.IsClaimedBy(owner))
            {
                // A live ceremony ribbon owns this material's texture and
                // transform; re-applying the panel RT here would leave the
                // ribbon's arc-slice transform sampling the panel's own canvas.
                if (!panel.RibbonCaptured)
                    ShipPowerDisplay.ApplyTextureToMaterial(panel.SurfaceMaterial, panel.RenderTexture);
                return;
            }

            ReleaseSurfaceClaim(panel);
            panel.DestroySurface();
            MonitorWallFace selectedFace = null;
            string selectionLog = null;
            if (_faceMap == null || !_faceMap.TryClaimNearestFace(
                    targetRt,
                    owner,
                    out selectedFace,
                    out selectionLog))
            {
                WarnMissingSurface(selectionLog ?? "shared face map is unavailable");
                return;
            }

            MeshRenderer sourceRenderer = _faceMap.SourceRenderer;
            Material sourceMaterial = _faceMap.SourceMaterial;
            Mesh surfaceMesh = _faceMap.BuildFacePlanarOverlayMesh(
                selectedFace,
                surfaceName + "Mesh",
                targetRt.right,
                targetRt.up);
            if (sourceRenderer == null || sourceMaterial == null || surfaceMesh == null)
            {
                selectedFace.Release(owner);
                WarnMissingSurface("shared face map could not build the planar overlay mesh");
                return;
            }

            Material surfaceMaterial = new Material(sourceMaterial)
            {
                name = sourceMaterial.name + "_" + surfaceName
            };
            ShipPowerDisplay.ApplyTextureToMaterial(surfaceMaterial, panel.RenderTexture);

            GameObject surfaceGo = new GameObject(surfaceName, typeof(MeshFilter), typeof(MeshRenderer));
            surfaceGo.transform.SetParent(sourceRenderer.transform, false);
            MeshFilter filter = surfaceGo.GetComponent<MeshFilter>();
            MeshRenderer renderer = surfaceGo.GetComponent<MeshRenderer>();
            filter.sharedMesh = surfaceMesh;
            renderer.sharedMaterial = surfaceMaterial;
            renderer.receiveShadows = false;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            SetLayerRecursive(surfaceGo, sourceRenderer.gameObject.layer);
            panel.SurfaceRoot = surfaceGo;
            panel.SurfaceRenderer = renderer;
            panel.SurfaceMaterial = surfaceMaterial;
            panel.SurfaceMesh = surfaceMesh;
            panel.SourceRect = targetRt;
            panel.Face = selectedFace;
            panel.FaceOwner = owner;
            panel.FaceMapGeneration = _faceMap.Generation;
            _warnedMissingSurface = false;
            ShipSystemsBootstrap.Log.LogInfo($"[LGUShipSystems] Bound {surfaceName} to a physical monitor face: {selectionLog}.");
        }

        private static void ReleaseSurfaceClaim(MonitorPanel panel)
        {
            if (panel?.Face != null && !string.IsNullOrEmpty(panel.FaceOwner))
                panel.Face.Release(panel.FaceOwner);
            if (panel != null)
            {
                panel.Face = null;
                panel.FaceOwner = null;
                panel.FaceMapGeneration = -1;
            }
        }

        private void WarnMissingSurface(string reason)
        {
            if (_warnedMissingSurface)
                return;

            _warnedMissingSurface = true;
            ShipSystemsBootstrap.Log.LogWarning($"[LGUShipSystems] Physical quota/deadline monitor surface unavailable ({reason}); vanilla monitor UI restored.");
            RestoreVanillaSources();
        }

        private bool RefreshContent(bool force)
        {
            if (!force && Time.unscaledTime < _nextContentRefreshAt)
                return false;
            _nextContentRefreshAt = Time.unscaledTime + 0.2f;

            TimeOfDay time = TimeOfDay.Instance;
            StartOfRound sor = StartOfRound.Instance;
            string profitValue;
            string deadlineValue;
            if (_presentationActive)
            {
                profitValue = _presentationProfitValue;
                deadlineValue = _presentationDeadlineValue;
            }
            else
            {
                int fulfilled = time != null ? Mathf.Max(0, time.quotaFulfilled) : 0;
                int quota = time != null ? Mathf.Max(0, time.profitQuota) : 0;
                profitValue = $"${fulfilled.ToString("N0", CultureInfo.InvariantCulture)} / ${quota.ToString("N0", CultureInfo.InvariantCulture)}";
                if (sor != null && sor.isChallengeFile)
                {
                    deadlineValue = "NO LIMIT";
                }
                else
                {
                    int days = time != null ? Mathf.Max(0, time.daysUntilDeadline) : 0;
                    deadlineValue = days == 1 ? "1 DAY" : $"{days} DAYS";
                }
            }

            bool changed = force ||
                !string.Equals(_lastProfitValue, profitValue, StringComparison.Ordinal) ||
                !string.Equals(_lastDeadlineValue, deadlineValue, StringComparison.Ordinal);
            if (!changed)
                return false;

            if (_profitPanel?.ValueText != null) _profitPanel.ValueText.text = profitValue;
            if (_deadlinePanel?.ValueText != null) _deadlinePanel.ValueText.text = deadlineValue;
            _lastProfitValue = profitValue;
            _lastDeadlineValue = deadlineValue;
            return true;
        }

        // Piggybacks on content renders only — never drives a render itself
        // (an HDRP Camera.Render() per beam step is what caused the 2026-07-22
        // ship FPS regression).
        private void UpdateScanBeamPositions()
        {
            if (_poweredVisualOff)
                return;

            float phase = Mathf.Repeat(Time.unscaledTime / 5.4f, 1f);
            float y = Mathf.Lerp(18f, RenderHeight - 18f, phase);
            if (_profitPanel?.ScanBeam != null) _profitPanel.ScanBeam.anchoredPosition = new Vector2(0f, y);
            if (_deadlinePanel?.ScanBeam != null) _deadlinePanel.ScanBeam.anchoredPosition = new Vector2(0f, y);
        }

        private void ApplySurfaceVisibility()
        {
            bool showProfit = !_externalTakeoverActive && !_poweredVisualOff &&
                _profitBackground != null && _profitBackground.gameObject.activeInHierarchy;
            bool showDeadline = !_externalTakeoverActive && !_poweredVisualOff &&
                _deadlineBackground != null && _deadlineBackground.gameObject.activeInHierarchy;
            SetSurfaceEnabled(_profitPanel, showProfit);
            SetSurfaceEnabled(_deadlinePanel, showDeadline);
        }

        private static void SetSurfaceEnabled(MonitorPanel panel, bool enabled)
        {
            if (panel?.SurfaceRenderer != null)
                panel.SurfaceRenderer.enabled = enabled;
        }

        private static void EnsurePanelRig(ref MonitorPanel panel, string key, string header, OffscreenRigSlot slot)
        {
            if (panel != null && panel.Root != null && panel.RenderTexture != null)
                return;

            panel?.Destroy();
            panel = new MonitorPanel();
            panel.Root = new GameObject($"LGUShipSystems_{key}MonitorRenderRig");
            UnityEngine.Object.DontDestroyOnLoad(panel.Root);
            panel.Root.transform.position = new Vector3(
                OffscreenRigParking.SlotX(slot),
                OffscreenRigParking.ParkingHeight,
                0f);
            if (!OffscreenRigParking.Fits(RenderWidth * 0.5f, RenderHeight * 0.5f))
            {
                ShipSystemsBootstrap.Log.LogWarning(
                    $"[LGUShipSystems] {key} monitor rig exceeds its parking slot; " +
                    "it may be captured by a neighbouring rig's camera.");
            }

            panel.RenderTexture = new RenderTexture(RenderWidth, RenderHeight, 0, RenderTextureFormat.ARGB32)
            {
                name = $"LGUShipSystems_{key}MonitorRT",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                antiAliasing = 1
            };
            panel.RenderTexture.Create();

            GameObject cameraGo = new GameObject($"{key}MonitorCamera");
            cameraGo.transform.SetParent(panel.Root.transform, false);
            cameraGo.transform.localPosition = new Vector3(0f, 0f, -10f);
            panel.Camera = cameraGo.AddComponent<Camera>();
            panel.Camera.clearFlags = CameraClearFlags.SolidColor;
            panel.Camera.backgroundColor = ShipUiTheme.MonitorBackground;
            panel.Camera.orthographic = true;
            panel.Camera.orthographicSize = RenderHeight * 0.5f;
            panel.Camera.aspect = RenderWidth / (float)RenderHeight;
            panel.Camera.nearClipPlane = 0.1f;
            panel.Camera.farClipPlane = 30f;
            panel.Camera.cullingMask = 1 << 5;
            panel.Camera.targetTexture = panel.RenderTexture;
            panel.Camera.enabled = false;

            // Manually driven (enabled = false, rendered via explicit Camera.Render()
            // calls). Under HDRP a camera without HDAdditionalCameraData cannot resolve
            // into its assigned RenderTexture and instead stomps the backbuffer with its
            // clear color. Mirrors ShipTurretController.Core.cs's manual-camera pattern.
            HDAdditionalCameraData hdrp = cameraGo.AddComponent<HDAdditionalCameraData>();
            hdrp.clearColorMode = HDAdditionalCameraData.ClearColorMode.Color;
            hdrp.backgroundColorHDR = panel.Camera.backgroundColor;

            GameObject canvasGo = new GameObject($"{key}MonitorCanvas", typeof(RectTransform));
            canvasGo.transform.SetParent(panel.Root.transform, false);
            panel.Canvas = canvasGo.AddComponent<Canvas>();
            panel.Canvas.renderMode = RenderMode.WorldSpace;
            panel.Canvas.worldCamera = panel.Camera;
            RectTransform canvasRt = canvasGo.GetComponent<RectTransform>();
            canvasRt.sizeDelta = new Vector2(RenderWidth, RenderHeight);
            Image background = canvasGo.AddComponent<Image>();
            background.color = ShipUiTheme.MonitorBackground;
            background.raycastTarget = false;

            CreateScanLines(canvasRt);
            panel.ScanBeam = CreateScanBeam(canvasRt);
            panel.BorderParts.Clear();
            CreateBorder(canvasRt, ShipFlightState.AccentDim, 5f, panel.BorderParts);

            panel.HeaderText = CreateText(canvasRt, "Header", 50f, TextAlignmentOptions.Center, ShipUiTheme.MonitorLabel);
            panel.HeaderText.fontStyle = FontStyles.Bold;
            panel.HeaderText.text = header;
            SetOffsets(panel.HeaderText.rectTransform, new Vector2(24f, 270f), new Vector2(-24f, -22f));

            panel.ValueText = CreateText(canvasRt, "Value", 66f, TextAlignmentOptions.Center, ShipFlightState.AccentDim);
            panel.ValueText.fontStyle = FontStyles.Bold;
            panel.ValueText.enableAutoSizing = true;
            panel.ValueText.fontSizeMin = 36f;
            panel.ValueText.fontSizeMax = 66f;
            SetOffsets(panel.ValueText.rectTransform, new Vector2(24f, 44f), new Vector2(-24f, -132f));
            SetLayerRecursive(panel.Root, 5);

            // Only enabled around this rig's own render. Every offscreen rig
            // shares the UI layer, so a canvas left enabled at rest is
            // composited into any other rig's render whose frustum reaches it.
            panel.Canvas.enabled = false;
        }

        private void RenderPanels()
        {
            RenderPanel(_profitPanel);
            RenderPanel(_deadlinePanel);
        }

        private static void RenderPanel(MonitorPanel panel)
        {
            if (panel?.Camera == null || panel.RenderTexture == null)
                return;

            if (panel.Canvas != null) panel.Canvas.enabled = true;
            try
            {
                Canvas.ForceUpdateCanvases();

                // The value text is the only auto-sized text in the system, and
                // a canvas rebuild alone leaves it on the previous frame's SDF
                // scale ratio: the glyphs render soft and stay soft until the
                // next content change re-renders the panel. The mesh is forced
                // here, on the manual-render path only, so the render sees
                // converged text. The value text is forced twice because the
                // first pass is what picks the auto-size point; the second
                // rebuilds the mesh against it. Same pattern as
                // QuotaUnlockAnnouncement's pre-render force.
                if (panel.HeaderText != null) panel.HeaderText.ForceMeshUpdate(true, true);
                if (panel.ValueText != null)
                {
                    panel.ValueText.ForceMeshUpdate(true, true);
                    panel.ValueText.ForceMeshUpdate(true, true);
                }

                panel.Camera.Render();
            }
            catch (Exception ex)
            {
                if (ShipSystemsBootstrap.VerboseLogging.Value)
                    ShipSystemsBootstrap.Log.LogWarning($"[LGUShipSystems] Small-monitor manual render failed: {ex.Message}");
            }
            finally
            {
                if (panel.Canvas != null) panel.Canvas.enabled = false;
            }
        }

        private static TextMeshProUGUI CreateText(Transform parent, string name, float size, TextAlignmentOptions alignment, Color color)
        {
            GameObject go = CreateRect(parent, name, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f));
            TextMeshProUGUI text = go.AddComponent<TextMeshProUGUI>();
            text.fontSize = size;
            text.alignment = alignment;
            text.enableWordWrapping = false;
            text.richText = true;
            text.color = color;
            text.raycastTarget = false;
            AssignVanillaFont(text);
            return text;
        }

        private static void AssignVanillaFont(TextMeshProUGUI text)
        {
            TextMeshProUGUI levelText = StartOfRound.Instance != null
                ? StartOfRound.Instance.screenLevelDescription
                : null;
            if (levelText != null && levelText.font != null)
            {
                text.font = levelText.font;
                if (levelText.fontSharedMaterial != null)
                    text.fontSharedMaterial = levelText.fontSharedMaterial;
                return;
            }

            if (HUDManager.Instance != null && HUDManager.Instance.clockNumber != null && HUDManager.Instance.clockNumber.font != null)
                text.font = HUDManager.Instance.clockNumber.font;
        }

        private static void CreateScanLines(RectTransform parent)
        {
            for (int i = 0; i < 10; i++)
            {
                GameObject line = CreateRect(parent, $"ScanLine{i:00}", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0.5f));
                RectTransform rt = line.GetComponent<RectTransform>();
                rt.anchoredPosition = new Vector2(0f, 34f + i * 35f);
                rt.sizeDelta = new Vector2(0f, 2f);
                Image image = line.AddComponent<Image>();
                image.color = ShipUiTheme.MonitorScanline;
                image.raycastTarget = false;
            }
        }

        private static RectTransform CreateScanBeam(RectTransform parent)
        {
            GameObject beam = CreateRect(parent, "MovingScanBeam", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0.5f));
            RectTransform rt = beam.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(0f, 12f);
            Image image = beam.AddComponent<Image>();
            image.color = ShipUiTheme.MonitorScanBeam;
            image.raycastTarget = false;
            return rt;
        }

        private static void CreateBorder(RectTransform parent, Color color, float thickness, List<Image> trackedImages)
        {
            CreateBorderEdge(parent, "BorderTop", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -thickness), Vector2.zero, color, trackedImages);
            CreateBorderEdge(parent, "BorderBottom", Vector2.zero, new Vector2(1f, 0f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(0f, thickness), color, trackedImages);
            CreateBorderEdge(parent, "BorderLeft", Vector2.zero, new Vector2(0f, 1f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(thickness, 0f), color, trackedImages);
            CreateBorderEdge(parent, "BorderRight", new Vector2(1f, 0f), Vector2.one, new Vector2(1f, 0.5f), new Vector2(-thickness, 0f), Vector2.zero, color, trackedImages);
        }

        private static void CreateBorderEdge(RectTransform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 offsetMin, Vector2 offsetMax, Color color, List<Image> trackedImages)
        {
            GameObject edge = CreateRect(parent, name, anchorMin, anchorMax, pivot);
            RectTransform rt = edge.GetComponent<RectTransform>();
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
            Image image = edge.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            if (trackedImages != null)
                trackedImages.Add(image);
        }

        /// <summary>
        /// Repaints what the panel builder wrote once at creation. Both faces
        /// are repainted in the same pass, because the whole point of a shared
        /// flight state is that no two faces sit on different colours.
        /// </summary>
        private void ApplyFlightAccent()
        {
            ApplyFlightAccent(_profitPanel);
            ApplyFlightAccent(_deadlinePanel);
        }

        private static void ApplyFlightAccent(MonitorPanel panel)
        {
            if (panel == null)
                return;

            Color accent = ShipFlightState.AccentDim;
            if (panel.ValueText != null)
                panel.ValueText.color = accent;
            for (int i = 0; i < panel.BorderParts.Count; i++)
            {
                Image image = panel.BorderParts[i];
                if (image != null)
                    image.color = accent;
            }
        }

        private static GameObject CreateRect(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            return go;
        }

        private static void SetOffsets(RectTransform rt, Vector2 offsetMin, Vector2 offsetMax)
        {
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
        }

        private static void SetLayerRecursive(GameObject root, int layer)
        {
            if (root == null)
                return;
            root.layer = layer;
            for (int i = 0; i < root.transform.childCount; i++)
                SetLayerRecursive(root.transform.GetChild(i).gameObject, layer);
        }

        private sealed class MonitorPanel
        {
            internal GameObject Root;
            internal RenderTexture RenderTexture;
            internal Camera Camera;
            internal Canvas Canvas;
            internal TextMeshProUGUI HeaderText;
            internal TextMeshProUGUI ValueText;
            internal RectTransform ScanBeam;
            internal GameObject SurfaceRoot;
            internal MeshRenderer SurfaceRenderer;
            internal Material SurfaceMaterial;
            internal Mesh SurfaceMesh;
            internal RectTransform SourceRect;
            internal MonitorWallFace Face;
            internal string FaceOwner;
            internal int FaceMapGeneration = -1;
            internal readonly List<Image> BorderParts = new List<Image>();

            /// <summary>
            /// The ceremony ribbon's capture of this panel's surface material.
            /// Dies with the surface: a binding for a destroyed material has
            /// nothing left to restore.
            /// </summary>
            internal MonitorMaterialBinding SurfaceBinding;
            internal bool RibbonCaptured;

            internal void DestroySurface()
            {
                if (SurfaceRoot != null) UnityEngine.Object.Destroy(SurfaceRoot);
                if (SurfaceMaterial != null) UnityEngine.Object.Destroy(SurfaceMaterial);
                if (SurfaceMesh != null) UnityEngine.Object.Destroy(SurfaceMesh);
                SurfaceRoot = null;
                SurfaceRenderer = null;
                SurfaceMaterial = null;
                SurfaceMesh = null;
                SourceRect = null;
                SurfaceBinding = null;
                RibbonCaptured = false;
            }

            internal void Destroy()
            {
                DestroySurface();
                if (Root != null) UnityEngine.Object.Destroy(Root);
                Root = null;
                Camera = null;
                Canvas = null;
                HeaderText = null;
                ValueText = null;
                ScanBeam = null;
                BorderParts.Clear();
                if (RenderTexture != null)
                {
                    if (RenderTexture.IsCreated()) RenderTexture.Release();
                    UnityEngine.Object.Destroy(RenderTexture);
                }
                RenderTexture = null;
            }
        }
    }
}
