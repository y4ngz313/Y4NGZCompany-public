using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.UI;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.ShipSystems.Layout;
using Y4NGZCompany.ShipSystems.MonitorRow;
using Y4NGZCompany.ShipSystems.Rendering;

namespace Y4NGZCompany.ShipSystems.Power
{
    internal sealed class ShipPowerDisplay
    {
        private const int RenderWidth = 512;
        private const int RenderHeight = 384;
        private const int FuelFillQuantizationSteps = 100;
        private const float FuelFillAreaWidth = 356f;
        private const string MonitorOverlayName = "LGUShipSystems_SecondRowFarRightPowerOverlay";
        private const string MonitorFaceOwner = "LGUShipSystems:FuelPower";
        private const string MonitorTakeoverOwner = "LGUShipSystems:FuelPower:Takeover";
        private const string MonitorPresentationOwner = "LGUShipSystems:FuelPower:Presentation";

        private readonly ShipSystemsController _controller;
        private readonly MonitorWallFaceMap _faceMap;

        private GameObject _root;
        private RenderTexture _renderTexture;
        private Camera _camera;
        private Canvas _canvas;
        private Image _backgroundImage;
        private TextMeshProUGUI _fuelAmountText;
        private Image _fuelGaugeFill;
        private Image _fuelGaugeBack;
        private RectTransform _scanBeam;
        private readonly List<Image> _fuelGaugeOutlineParts = new List<Image>();
        private readonly List<Image> _borderParts = new List<Image>();
        // Everything inside the frame: the header, the gauge and the readout,
        // plus the travelling beam that only makes sense over content. The
        // chrome around them — background, scan lines, border — is never in
        // this list, so the placeholder is exactly the panel minus its data.
        private readonly List<GameObject> _contentParts = new List<GameObject>();
        private GameObject _monitorOverlayRoot;
        private MeshRenderer _monitorOverlayRenderer;
        private Material _monitorOverlayMaterial;
        private MonitorMaterialBinding _monitorOverlayBinding;
        private Mesh _monitorOverlayMesh;
        private MonitorWallFace _monitorOverlayFace;
        private int _monitorOverlayGeneration = -1;

        private bool _warnedMissingPowerOverlay;
        private bool _externalTakeoverActive;
        private Texture _externalTakeoverTexture;
        private bool _presentationActive;
        private Texture _presentationTexture;

        // The ceremony marquee riding the presentation binding. When active,
        // the presentation texture is a wrap-repeat ribbon tile and the face
        // samples its own arc slice of it instead of the full tile.
        private bool _presentationRibbonActive;
        private float _presentationRibbonPeriod;
        private float _presentationRibbonOffset;
        private bool _poweredVisualOff;
        private bool _contentEnabled = true;
        private bool _hasRenderedAtLeastOnce;
        private bool _needsRender = true;
        private string _lastFuelAmountLabel = string.Empty;
        private int _lastFuelFillLevel = -1;
        private float _nextRefreshAt;
        private float _nextMonitorProbeAt;

        internal ShipPowerDisplay(ShipSystemsController controller, MonitorWallFaceMap faceMap)
        {
            _controller = controller;
            _faceMap = faceMap;
            ShipFlightState.PhaseChanged += OnFlightPhaseChanged;
        }

        /// <summary>
        /// The fuel face carries the same flight-state colour as the row and the
        /// two styled faces. Most of its colours are written once at creation,
        /// so a phase change has to force the next refresh to repaint them.
        /// </summary>
        private void OnFlightPhaseChanged(ShipFlightPhase phase)
        {
            MarkDirty();
        }

        private bool HasMonitorOverlay => _monitorOverlayRoot != null && _monitorOverlayRenderer != null && _monitorOverlayMaterial != null;

        internal void Ensure()
        {
            bool createdRig = _root == null || _renderTexture == null;
            EnsureRenderRig();
            if (_externalTakeoverActive || _presentationActive)
                return;

            if (createdRig || (!HasMonitorOverlay && Time.unscaledTime >= _nextMonitorProbeAt))
            {
                _nextMonitorProbeAt = Time.unscaledTime + 1.5f;
                EnsureSecondRowFarRightPowerOverlay();
            }

            if (createdRig)
                _needsRender = true;

            Refresh(force: createdRig || !_hasRenderedAtLeastOnce);
        }

        internal void Tick()
        {
            if (_root == null || _renderTexture == null)
                Ensure();

            // A presentation scope owns this face until it releases. The fuel
            // readout must not quietly reappear underneath a Company broadcast.
            if (_externalTakeoverActive || _presentationActive)
                return;

            if (Time.unscaledTime >= _nextMonitorProbeAt)
            {
                _nextMonitorProbeAt = Time.unscaledTime + 1.5f;
                EnsureSecondRowFarRightPowerOverlay();
            }

            // Content-change-only rendering: every manual HDRP Camera.Render()
            // costs multiple milliseconds of main-thread time, and the timer-
            // driven scan-beam re-render (~8/s per panel across the three CRT
            // panels) dragged the ship from ~144fps to ~60 (profiled
            // 2026-07-22). The beam now only advances when a content change
            // triggers a render anyway.
            Refresh(force: false);
        }

        internal void SetExternalTakeoverActive(bool active, Texture takeoverTexture = null)
        {
            if (_externalTakeoverActive == active &&
                (!active || _externalTakeoverTexture == takeoverTexture))
                return;

            if (active)
            {
                // A takeover outranks a presentation. Release the presentation
                // first so its captured original is the real one, not the
                // takeover's own binding.
                if (_presentationActive)
                    SetPresentationActive(false, null);

                // Keep the face-only overlay alive. That is what lets the
                // takeover paint this screen without ever touching bezel UVs.
                if (!HasMonitorOverlay)
                {
                    EnsureRenderRig();
                    EnsureSecondRowFarRightPowerOverlay();
                }

                _externalTakeoverActive = true;
                _externalTakeoverTexture = takeoverTexture;
                if (!HasMonitorOverlay || takeoverTexture == null)
                    return;

                if (_monitorOverlayFace != null)
                {
                    _monitorOverlayFace.Release(MonitorFaceOwner);
                    if (!_monitorOverlayFace.TryClaim(MonitorTakeoverOwner, out string claimError))
                    {
                        _monitorOverlayFace.TryClaim(MonitorFaceOwner, out _);
                        ShipSystemsBootstrap.Log.LogWarning(
                            "[LGUShipSystems] Fuel monitor could not surrender to takeover: " + claimError + ".");
                        return;
                    }
                }

                _monitorOverlayBinding ??= new MonitorMaterialBinding(_monitorOverlayMaterial);
                _monitorOverlayBinding.Capture();
                _monitorOverlayBinding.Apply(takeoverTexture, Vector2.one, Vector2.zero);
                _monitorOverlayRenderer.enabled = true;
                return;
            }

            if (!_externalTakeoverActive)
                return;

            _monitorOverlayBinding?.Restore();
            if (_monitorOverlayFace != null)
            {
                _monitorOverlayFace.Release(MonitorTakeoverOwner);
                if (!_monitorOverlayFace.TryClaim(MonitorFaceOwner, out _))
                    RestoreMonitor();
            }
            _externalTakeoverActive = false;
            _externalTakeoverTexture = null;
            _needsRender = true;
            Ensure();
        }

        internal void UpdateExternalTakeoverTexture(Texture takeoverTexture)
        {
            if (!_externalTakeoverActive || takeoverTexture == null)
                return;

            _externalTakeoverTexture = takeoverTexture;
            if (!HasMonitorOverlay || _monitorOverlayBinding == null)
                return;

            _monitorOverlayBinding.Apply(takeoverTexture, Vector2.one, Vector2.zero);
            _monitorOverlayRenderer.enabled = true;
        }

        internal void MarkDirty()
        {
            _needsRender = true;
            _nextRefreshAt = 0f;
        }

        /// <summary>
        /// Whether the fuel readout itself is shown. The display exists — and
        /// keeps its claim on the reference row's far-right face — whatever this
        /// says: it is that face's only claimant, and an unclaimed face is one
        /// the takeover and the quota ceremony both skip, leaving a dead screen
        /// in the middle of every event (issue #564). With content off the face
        /// still carries the row's chrome — the monitor background, its scan
        /// lines and the same 5px accent border the quota and deadline panels
        /// draw — and nothing inside the frame.
        /// </summary>
        internal void SetContentEnabled(bool enabled)
        {
            if (_contentEnabled == enabled)
                return;

            _contentEnabled = enabled;
            // The readout's change detection describes content that was just
            // taken off the screen; a re-enabled panel has to repaint from
            // scratch rather than compare against what it last showed.
            _lastFuelFillLevel = -1;
            _lastFuelAmountLabel = string.Empty;
            ApplyContentVisibility();
            MarkDirty();
        }

        private void ApplyContentVisibility()
        {
            for (int i = 0; i < _contentParts.Count; i++)
            {
                GameObject part = _contentParts[i];
                if (part != null && part.activeSelf != _contentEnabled)
                    part.SetActive(_contentEnabled);
            }
        }

        /// <summary>
        /// Joins a ship-wide presentation such as the quota reward. The face
        /// keeps its overlay mesh and its captured original binding, so nothing
        /// touches bezel UVs and restoration is exact. The texture may arrive
        /// after entry, because the page that supplies it renders on an
        /// observed frame.
        /// </summary>
        internal void SetPresentationActive(bool active, Texture presentationTexture)
        {
            // Any plain presentation handoff supersedes a ribbon binding: the
            // ribbon path re-arms itself through SetPresentationRibbon after
            // this method has done the claim and capture work.
            _presentationRibbonActive = false;
            if (active)
            {
                if (_externalTakeoverActive)
                {
                    // The takeover already owns this face; remember the intent
                    // so nothing repaints if the takeover ends first.
                    _presentationActive = true;
                    _presentationTexture = presentationTexture;
                    return;
                }

                bool firstEntry = !_presentationActive;
                if (!HasMonitorOverlay)
                {
                    EnsureRenderRig();
                    EnsureSecondRowFarRightPowerOverlay();
                }

                _presentationActive = true;
                _presentationTexture = presentationTexture;
                if (!HasMonitorOverlay)
                    return;

                if (firstEntry)
                {
                    if (_monitorOverlayFace != null)
                    {
                        _monitorOverlayFace.Release(MonitorFaceOwner);
                        if (!_monitorOverlayFace.TryClaim(MonitorPresentationOwner, out string claimError))
                        {
                            _monitorOverlayFace.TryClaim(MonitorFaceOwner, out _);
                            _presentationActive = false;
                            ShipSystemsBootstrap.Log.LogWarning(
                                "[LGUShipSystems] Fuel monitor could not join the presentation: " + claimError + ".");
                            return;
                        }
                    }

                    _monitorOverlayBinding ??= new MonitorMaterialBinding(_monitorOverlayMaterial);
                    _monitorOverlayBinding.Capture();
                }

                if (presentationTexture == null)
                    return;

                _monitorOverlayBinding?.Apply(presentationTexture, Vector2.one, Vector2.zero);
                _monitorOverlayRenderer.enabled = !_poweredVisualOff;
                return;
            }

            if (!_presentationActive)
                return;

            _presentationActive = false;
            _presentationTexture = null;
            if (_externalTakeoverActive)
                return;

            _monitorOverlayBinding?.Restore();
            if (_monitorOverlayFace != null)
            {
                _monitorOverlayFace.Release(MonitorPresentationOwner);
                if (!_monitorOverlayFace.TryClaim(MonitorFaceOwner, out _))
                    RestoreMonitor();
            }
            _needsRender = true;
            Ensure();
        }

        /// <summary>
        /// The ceremony's middle-row marquee on the fuel face. Rides the
        /// ordinary presentation entry — same claim, same captured original,
        /// same restore — and only differs in the texture transform, which maps
        /// this face's arc slice of the shared ribbon. A default ribbon drops
        /// back to whatever plain presentation texture the scope last supplied.
        /// </summary>
        internal void SetPresentationRibbon(MonitorRowCeremonyRibbon ribbon)
        {
            if (ribbon.Texture == null)
            {
                _presentationRibbonActive = false;
                _presentationRibbonPeriod = 0f;
                if (_presentationActive && !_externalTakeoverActive && _presentationTexture != null)
                    _monitorOverlayBinding?.Apply(_presentationTexture, Vector2.one, Vector2.zero);
                return;
            }

            _presentationRibbonPeriod = ribbon.PeriodWorldLength;
            _presentationRibbonOffset = ribbon.Offset;
            SetPresentationActive(true, ribbon.Texture);
            if (!_presentationActive ||
                _externalTakeoverActive ||
                _monitorOverlayBinding == null ||
                !ReferenceEquals(_presentationTexture, ribbon.Texture))
            {
                return;
            }

            _presentationRibbonActive = true;
            ApplyPresentationRibbonTransform();
        }

        /// <summary>
        /// Per-frame marquee travel: one texture-transform write and no
        /// render. No-ops unless the ribbon actually holds the face.
        /// </summary>
        internal void UpdatePresentationScroll(float uOffset)
        {
            if (!_presentationRibbonActive || !_presentationActive || _externalTakeoverActive)
                return;

            _presentationRibbonOffset = uOffset;
            ApplyPresentationRibbonTransform();
        }

        // A face-sized window for the arc-less fallback, the middle-row face
        // tile's 256 px over the 704 px belt tile. Half a period of extra phase
        // keeps even the fallback off the first panel's glyphs: a full tile or
        // a zero-phase window both read as a duplicate of panel one.
        private const float RibbonFallbackWindowFraction = 256f / 704f;
        private const float RibbonFallbackPhase = 0.5f;

        private void ApplyPresentationRibbonTransform()
        {
            if (_monitorOverlayMaterial == null)
                return;

            float scaleX;
            float offsetX;
            if (_monitorOverlayFace != null && _presentationRibbonPeriod > 0.0001f)
            {
                // The same row-span period the styled panels use — see
                // CeremonyCameraMonitorBinding.ResolveRowPeriod. This face sits
                // at the far end of the row, which is exactly where the shorter
                // published period wrapped its window back onto panel one.
                MonitorRowCeremonyMath.ComputeRibbonFaceTransform(
                    _monitorOverlayFace.ArcMin,
                    _monitorOverlayFace.ArcWidth,
                    CeremonyCameraMonitorBinding.ResolveRowPeriod(
                        _monitorOverlayFace, _presentationRibbonPeriod),
                    _presentationRibbonOffset,
                    out scaleX,
                    out offsetX);
            }
            else
            {
                scaleX = RibbonFallbackWindowFraction;
                offsetX = Mathf.Repeat(_presentationRibbonOffset + RibbonFallbackPhase, 1f);
            }

            MonitorMaterialBinding.SetTextureTransform(
                _monitorOverlayMaterial,
                new Vector2(scaleX, 1f),
                new Vector2(offsetX, 0f));
        }

        /// <summary>
        /// Ship power drives the physical screen: the overlay is emissive and is
        /// not covered by mapScreen.SwitchScreenOn, so it must go dark itself.
        /// </summary>
        internal void SetPoweredVisual(bool powered)
        {
            bool off = !powered;
            if (_poweredVisualOff == off)
                return;

            _poweredVisualOff = off;
            if (_monitorOverlayRenderer != null)
                _monitorOverlayRenderer.enabled = _externalTakeoverActive || (!off && (!_presentationActive || _presentationTexture != null));
            if (!off)
                MarkDirty();
        }

        internal void Destroy()
        {
            ShipFlightState.PhaseChanged -= OnFlightPhaseChanged;
            RestoreMonitor();

            if (_root != null)
                UnityEngine.Object.Destroy(_root);
            _root = null;
            _camera = null;
            _canvas = null;
            _backgroundImage = null;
            _fuelAmountText = null;
            _fuelGaugeFill = null;
            _fuelGaugeBack = null;
            _scanBeam = null;
            _fuelGaugeOutlineParts.Clear();
            _borderParts.Clear();
            _contentParts.Clear();
            _lastFuelFillLevel = -1;

            if (_renderTexture != null)
            {
                if (_renderTexture.IsCreated())
                    _renderTexture.Release();
                UnityEngine.Object.Destroy(_renderTexture);
            }
            _renderTexture = null;
        }

        private void EnsureRenderRig()
        {
            if (_root != null && _renderTexture != null) return;

            _root = new GameObject("LGUShipSystems_PowerMonitorRenderRig");
            UnityEngine.Object.DontDestroyOnLoad(_root);
            _root.transform.position = new Vector3(
                OffscreenRigParking.SlotX(OffscreenRigSlot.PowerFuel),
                OffscreenRigParking.ParkingHeight,
                0f);
            if (!OffscreenRigParking.Fits(RenderWidth * 0.5f, RenderHeight * 0.5f))
            {
                ShipSystemsBootstrap.Log.LogWarning(
                    "[LGUShipSystems] Power monitor rig exceeds its parking slot; " +
                    "it may be captured by a neighbouring rig's camera.");
            }

            _renderTexture = new RenderTexture(RenderWidth, RenderHeight, 0, RenderTextureFormat.ARGB32)
            {
                name = "LGUShipSystems_PowerMonitorRT",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                antiAliasing = 1
            };
            _renderTexture.Create();

            GameObject cameraGo = new GameObject("PowerMonitorCamera");
            cameraGo.transform.SetParent(_root.transform, false);
            cameraGo.transform.localPosition = new Vector3(0f, 0f, -10f);
            _camera = cameraGo.AddComponent<Camera>();
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = ShipUiTheme.MonitorBackground;
            _camera.orthographic = true;
            _camera.orthographicSize = RenderHeight * 0.5f;
            _camera.aspect = RenderWidth / (float)RenderHeight;
            _camera.nearClipPlane = 0.1f;
            _camera.farClipPlane = 30f;
            _camera.cullingMask = 1 << 5;
            _camera.targetTexture = _renderTexture;
            _camera.enabled = false;

            // Manually driven (enabled = false, rendered via explicit Camera.Render()
            // calls). Under HDRP a camera without HDAdditionalCameraData cannot resolve
            // into its assigned RenderTexture and instead stomps the backbuffer with its
            // clear color. Mirrors ShipTurretController.Core.cs's manual-camera pattern.
            HDAdditionalCameraData hdrp = cameraGo.AddComponent<HDAdditionalCameraData>();
            hdrp.clearColorMode = HDAdditionalCameraData.ClearColorMode.Color;
            hdrp.backgroundColorHDR = _camera.backgroundColor;

            GameObject canvasGo = new GameObject("PowerMonitorCanvas", typeof(RectTransform));
            canvasGo.transform.SetParent(_root.transform, false);
            canvasGo.transform.localPosition = Vector3.zero;
            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.WorldSpace;
            _canvas.worldCamera = _camera;

            RectTransform canvasRt = canvasGo.GetComponent<RectTransform>();
            canvasRt.sizeDelta = new Vector2(RenderWidth, RenderHeight);

            _backgroundImage = canvasGo.AddComponent<Image>();
            _backgroundImage.color = ShipUiTheme.MonitorBackground;

            CreateScanLines(canvasRt);
            _borderParts.Clear();
            _contentParts.Clear();
            CreateBorder(canvasRt, ShipFlightState.AccentDim, 5f, _borderParts);
            TextMeshProUGUI header = CreateText(canvasRt, "Header", 52f, TextAlignmentOptions.Center, ShipUiTheme.MonitorLabel);
            header.fontStyle = FontStyles.Bold;
            SetOffsets(header.rectTransform, new Vector2(28f, 286f), new Vector2(-28f, -22f));
            header.text = "SHIP FUEL";
            _contentParts.Add(header.gameObject);

            CreateFuelGauge(canvasRt);

            _fuelAmountText = CreateText(canvasRt, "FuelAmount", 74f, TextAlignmentOptions.Center, ShipFlightState.AccentDim);
            _fuelAmountText.fontStyle = FontStyles.Bold;
            SetOffsets(_fuelAmountText.rectTransform, new Vector2(34f, 22f), new Vector2(-34f, -268f));
            _contentParts.Add(_fuelAmountText.gameObject);

            _scanBeam = CreateScanBeam(canvasRt);
            // The beam sweeps a readout. Over an empty frame a stopped bar just
            // reads as a stray line, so it travels with the content.
            _contentParts.Add(_scanBeam.gameObject);

            SetLayerRecursive(_root, 5);
            ApplyContentVisibility();

            // Only enabled around this rig's own render. Every offscreen rig
            // shares the UI layer, so a canvas left enabled at rest is
            // composited into any other rig's render whose frustum reaches it.
            _canvas.enabled = false;
        }

        private void CreateFuelGauge(RectTransform canvasRt)
        {
            _fuelGaugeOutlineParts.Clear();

            GameObject gaugeGo = CreateRect(canvasRt, "FuelGauge", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            _contentParts.Add(gaugeGo);
            RectTransform gaugeRt = gaugeGo.GetComponent<RectTransform>();
            gaugeRt.anchoredPosition = new Vector2(0f, 20f);
            gaugeRt.sizeDelta = new Vector2(404f, 104f);

            // The trough is the state colour held well back, not a fixed green:
            // a green trough behind a blue fill is the one part of this face
            // that would refuse to follow the flight state.
            _fuelGaugeBack = CreateGaugeRect(gaugeRt, "GaugeBack", 0f, 0f, FuelFillAreaWidth, 62f, GaugeTroughColor(), null);

            _fuelGaugeFill = CreateGaugeRect(gaugeRt, "GaugeFill", -FuelFillAreaWidth * 0.5f, 0f, FuelFillAreaWidth, 62f, ShipFlightState.AccentDim, null);
            _fuelGaugeFill.rectTransform.pivot = new Vector2(0f, 0.5f);

            CreateGaugeRect(gaugeRt, "GaugeTop", 0f, 48f, 392f, 6f, ShipFlightState.AccentDim, _fuelGaugeOutlineParts);
            CreateGaugeRect(gaugeRt, "GaugeBottom", 0f, -48f, 392f, 6f, ShipFlightState.AccentDim, _fuelGaugeOutlineParts);
            CreateGaugeRect(gaugeRt, "GaugeLeft", -193f, 0f, 6f, 102f, ShipFlightState.AccentDim, _fuelGaugeOutlineParts);
            CreateGaugeRect(gaugeRt, "GaugeRight", 193f, 0f, 6f, 102f, ShipFlightState.AccentDim, _fuelGaugeOutlineParts);
        }

        private static Color GaugeTroughColor()
        {
            Color faint = ShipFlightState.AccentFaint;
            return new Color(faint.r * 0.55f, faint.g * 0.55f, faint.b * 0.55f, 0.52f);
        }

        private Image CreateGaugeRect(RectTransform parent, string name, float x, float y, float width, float height, Color color, List<Image> trackedImages)
        {
            GameObject go = CreateRect(parent, name, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(width, height);
            Image image = go.AddComponent<Image>();
            image.color = color;
            if (trackedImages != null)
                trackedImages.Add(image);
            return image;
        }

        // Place the fuel readout on the second-row far-right monitor only. The
        // black monitor material is shared with the unused top row, so this creates
        // a new overlay mesh from just the selected physical screen-face triangles.
        private void EnsureSecondRowFarRightPowerOverlay()
        {
            if (_renderTexture == null) return;

            if (HasMonitorOverlay &&
                _faceMap != null &&
                _faceMap.Ensure() &&
                _monitorOverlayGeneration == _faceMap.Generation &&
                _monitorOverlayFace != null &&
                _monitorOverlayFace.IsClaimedBy(MonitorFaceOwner))
            {
                ApplyTextureToMaterial(_monitorOverlayMaterial, _renderTexture);
                if (!_monitorOverlayRoot.activeSelf)
                    _monitorOverlayRoot.SetActive(true);
                _monitorOverlayRenderer.enabled = !_poweredVisualOff;
                return;
            }

            RestoreMonitor();

            if (_faceMap == null)
            {
                WarnMissingPowerOverlay("shared face map is missing");
                return;
            }

            if (!_faceMap.TryClaimReferenceRowFarRightFace(
                    MonitorFaceOwner,
                    out MonitorWallFace selectedFace,
                    out string selectionLog))
            {
                WarnMissingPowerOverlay(selectionLog);
                return;
            }

            MeshRenderer sourceRenderer = _faceMap.SourceRenderer;
            Material sourceMaterial = _faceMap.SourceMaterial;
            Mesh overlayMesh = _faceMap.BuildFaceLocalOverlayMesh(
                selectedFace,
                "LGUShipSystems_SecondRowFarRightPowerFaceMesh");
            if (sourceRenderer == null || sourceMaterial == null || overlayMesh == null)
            {
                selectedFace.Release(MonitorFaceOwner);
                WarnMissingPowerOverlay("shared face map could not build the fuel overlay mesh");
                return;
            }

            Material overlayMaterial = new Material(sourceMaterial)
            {
                name = sourceMaterial.name + "_LGUShipPowerFace"
            };
            ApplyTextureToMaterial(overlayMaterial, _renderTexture);

            GameObject overlayGo = new GameObject(MonitorOverlayName, typeof(MeshFilter), typeof(MeshRenderer));
            overlayGo.transform.SetParent(sourceRenderer.transform, false);
            MeshFilter overlayFilter = overlayGo.GetComponent<MeshFilter>();
            MeshRenderer overlayRenderer = overlayGo.GetComponent<MeshRenderer>();
            overlayFilter.sharedMesh = overlayMesh;
            overlayRenderer.sharedMaterial = overlayMaterial;
            overlayRenderer.receiveShadows = false;
            overlayRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            overlayRenderer.enabled = !_poweredVisualOff;

            SetLayerRecursive(overlayGo, sourceRenderer.gameObject.layer);
            _monitorOverlayRoot = overlayGo;
            _monitorOverlayRenderer = overlayRenderer;
            _monitorOverlayMaterial = overlayMaterial;
            _monitorOverlayBinding = new MonitorMaterialBinding(overlayMaterial);
            _monitorOverlayMesh = overlayMesh;
            _monitorOverlayFace = selectedFace;
            _monitorOverlayGeneration = _faceMap.Generation;
            _warnedMissingPowerOverlay = false;
            _needsRender = true;
            ShipSystemsBootstrap.Log.LogInfo(
                $"[LGUShipSystems] Ship fuel display overlay bound through the shared face map: {selectionLog}, " +
                $"localCenter={selectedFace.LocalBounds.center}, triangles={selectedFace.TriangleIndices.Count}.");
        }

        internal static void ApplyTextureToMaterial(Material material, Texture texture)
        {
            if (material == null || texture == null)
                return;

            try { material.mainTexture = texture; } catch { }
            SetTextureIfExists(material, "_UnlitColorMap", texture);
            SetTextureIfExists(material, "_BaseColorMap", texture);
            SetTextureIfExists(material, "_BaseMap", texture);
            SetTextureIfExists(material, "_MainTex", texture);
            SetTextureIfExists(material, "_EmissiveColorMap", texture);
            SetTextureIfExists(material, "_EmissionMap", texture);
            SetColorIfExists(material, "_BaseColor", Color.white);
            SetColorIfExists(material, "_Color", Color.white);
            SetColorIfExists(material, "_EmissiveColor", Color.white * 1.05f);
            SetColorIfExists(material, "_EmissiveColorLDR", Color.white);
            material.EnableKeyword("_EMISSION");
            material.EnableKeyword("_EMISSIVE_COLOR_MAP");
        }

        private static void SetTextureIfExists(Material material, string property, Texture texture)
        {
            try
            {
                if (material != null && material.HasProperty(property))
                    material.SetTexture(property, texture);
            }
            catch { }
        }

        private static void SetColorIfExists(Material material, string property, Color color)
        {
            try
            {
                if (material != null && material.HasProperty(property))
                    material.SetColor(property, color);
            }
            catch { }
        }

        private void WarnMissingPowerOverlay(string reason)
        {
            if (_warnedMissingPowerOverlay)
                return;

            _warnedMissingPowerOverlay = true;
            ShipSystemsBootstrap.Log.LogWarning($"[LGUShipSystems] No second-row far-right monitor overlay target found for the fuel display ({reason}); fuel readout stays hidden.");
        }

        private void RestoreMonitor()
        {
            if (_monitorOverlayFace != null)
            {
                _monitorOverlayFace.Release(MonitorFaceOwner);
                _monitorOverlayFace.Release(MonitorTakeoverOwner);
            }

            if (_monitorOverlayRoot != null)
                UnityEngine.Object.Destroy(_monitorOverlayRoot);
            if (_monitorOverlayMaterial != null)
                UnityEngine.Object.Destroy(_monitorOverlayMaterial);
            if (_monitorOverlayMesh != null)
                UnityEngine.Object.Destroy(_monitorOverlayMesh);
            _monitorOverlayRoot = null;
            _monitorOverlayRenderer = null;
            _monitorOverlayMaterial = null;
            _monitorOverlayBinding = null;
            _monitorOverlayMesh = null;
            _monitorOverlayFace = null;
            _monitorOverlayGeneration = -1;
        }

        private bool Refresh(bool force)
        {
            if (_fuelAmountText == null || _fuelGaugeFill == null || _fuelGaugeOutlineParts.Count == 0) return false;
            if (!force && Time.unscaledTime < _nextRefreshAt) return false;
            _nextRefreshAt = Time.unscaledTime + 0.2f;

            if (!_contentEnabled)
            {
                // Nothing on this face reads ship state any more, so the only
                // thing that can change is the frame's flight-state colour.
                if (!force && !_needsRender)
                    return false;

                ApplyBorderVisuals(ShipFlightState.AccentDim);
                RenderPowerDisplay();
                _hasRenderedAtLeastOnce = true;
                _needsRender = false;
                return true;
            }

            float capacity = Mathf.Max(1f, _controller.FuelCapacity);
            float pct01 = Mathf.Clamp01(_controller.Fuel / capacity);
            int fuelFillLevel = Mathf.Clamp(Mathf.RoundToInt(pct01 * FuelFillQuantizationSteps), 0, FuelFillQuantizationSteps);
            string fuelAmountLabel = Mathf.RoundToInt(Mathf.Clamp(_controller.Fuel, 0f, capacity)).ToString();

            bool fillChanged = _lastFuelFillLevel != fuelFillLevel;
            bool amountChanged = !string.Equals(_lastFuelAmountLabel, fuelAmountLabel, StringComparison.Ordinal);
            bool visualChanged = force || _needsRender || fillChanged || amountChanged;
            if (!visualChanged)
                return false;

            _fuelAmountText.text = fuelAmountLabel;
            _fuelAmountText.color = ShipFlightState.AccentDim;
            ApplyFuelGaugeVisuals(fuelFillLevel / (float)FuelFillQuantizationSteps);

            UpdateScanBeamPosition();
            RenderPowerDisplay();
            _hasRenderedAtLeastOnce = true;
            _needsRender = false;
            _lastFuelFillLevel = fuelFillLevel;
            _lastFuelAmountLabel = fuelAmountLabel;
            return true;
        }

        private void ApplyFuelGaugeVisuals(float displayedFuel01)
        {
            Color accent = ShipFlightState.AccentDim;
            for (int i = 0; i < _fuelGaugeOutlineParts.Count; i++)
            {
                Image image = _fuelGaugeOutlineParts[i];
                if (image != null)
                    image.color = accent;
            }

            ApplyBorderVisuals(accent);
            if (_fuelGaugeBack != null)
                _fuelGaugeBack.color = GaugeTroughColor();

            if (_fuelGaugeFill == null)
                return;

            float fill01 = Mathf.Clamp01(displayedFuel01);
            RectTransform fillRt = _fuelGaugeFill.rectTransform;
            fillRt.sizeDelta = new Vector2(FuelFillAreaWidth * fill01, fillRt.sizeDelta.y);
            _fuelGaugeFill.enabled = fill01 > 0f;
            _fuelGaugeFill.color = accent;
        }

        // Written once at creation, so they are repainted rather than being left
        // on whatever colour the ship was in when the rig built. The placeholder
        // panel repaints these and nothing else.
        private void ApplyBorderVisuals(Color accent)
        {
            for (int i = 0; i < _borderParts.Count; i++)
            {
                Image image = _borderParts[i];
                if (image != null)
                    image.color = accent;
            }
        }

        // Piggybacks on content renders only — never drives a render itself
        // (an HDRP Camera.Render() per beam step is what caused the 2026-07-22
        // ship FPS regression).
        private void UpdateScanBeamPosition()
        {
            if (_scanBeam == null || _poweredVisualOff)
                return;

            float phase = Mathf.Repeat(Time.unscaledTime / 4.8f, 1f);
            _scanBeam.anchoredPosition = new Vector2(0f, Mathf.Lerp(18f, RenderHeight - 18f, phase));
        }

        private void RenderPowerDisplay()
        {
            if (_camera == null || _renderTexture == null) return;
            if (_canvas != null) _canvas.enabled = true;
            try
            {
                Canvas.ForceUpdateCanvases();
                // Manual-render path only: the canvas rebuild does not
                // guarantee the text mesh is regenerated before the camera
                // resolves, so the readout is forced converged first.
                if (_fuelAmountText != null) _fuelAmountText.ForceMeshUpdate(true, true);
                _camera.Render();
            }
            catch (Exception ex)
            {
                if (ShipSystemsBootstrap.VerboseLogging.Value)
                    ShipSystemsBootstrap.Log.LogWarning($"[LGUShipSystems] Power monitor manual render failed: {ex.Message}");
            }
            finally
            {
                if (_canvas != null) _canvas.enabled = false;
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
            AssignVanillaFont(text);
            return text;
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

        private static void CreateScanLines(RectTransform parent)
        {
            for (int i = 0; i < 10; i++)
            {
                GameObject lineGo = CreateRect(parent, $"ScanLine{i:00}", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0.5f));
                RectTransform rt = lineGo.GetComponent<RectTransform>();
                float y = 36f + i * 44f;
                rt.anchoredPosition = new Vector2(0f, y);
                rt.sizeDelta = new Vector2(0f, 2f);
                Image image = lineGo.AddComponent<Image>();
                image.color = ShipUiTheme.MonitorScanline;
                image.raycastTarget = false;
            }
        }

        private static RectTransform CreateScanBeam(RectTransform parent)
        {
            GameObject beamGo = CreateRect(parent, "MovingScanBeam", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0.5f));
            RectTransform rt = beamGo.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(0f, 12f);
            Image image = beamGo.AddComponent<Image>();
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
            GameObject go = CreateRect(parent, name, anchorMin, anchorMax, pivot);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
            Image image = go.AddComponent<Image>();
            image.color = color;
            if (trackedImages != null)
                trackedImages.Add(image);
        }

        internal static void AssignVanillaFont(TextMeshProUGUI tmp)
        {
            TMP_FontAsset font = ResolveVanillaFont();
            if (font == null)
                return;

            tmp.font = font;

            // The material only travels with the font when it came from the
            // level description, which is where it was measured against.
            TextMeshProUGUI levelText = StartOfRound.Instance != null
                ? StartOfRound.Instance.screenLevelDescription
                : null;
            if (levelText != null && levelText.font == font && levelText.fontSharedMaterial != null)
                tmp.fontSharedMaterial = levelText.fontSharedMaterial;
        }

        /// <summary>
        /// The font these screens actually render with, for callers that need to
        /// know what it can draw rather than only to draw with it. The monitor
        /// row's scramble belt asks it which characters exist before choosing an
        /// alphabet: a missing glyph renders as a box, and a row of boxes is a
        /// bug report rather than an effect.
        /// </summary>
        internal static TMP_FontAsset ResolveVanillaFont()
        {
            TextMeshProUGUI levelText = StartOfRound.Instance != null
                ? StartOfRound.Instance.screenLevelDescription
                : null;
            if (levelText != null && levelText.font != null)
                return levelText.font;

            if (HUDManager.Instance != null &&
                HUDManager.Instance.clockNumber != null &&
                HUDManager.Instance.clockNumber.font != null)
            {
                return HUDManager.Instance.clockNumber.font;
            }

            TMP_FontAsset[] fonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
            for (int i = 0; i < fonts.Length; i++)
            {
                TMP_FontAsset font = fonts[i];
                if (font == null) continue;
                if (font.name.IndexOf("3270", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    font.name.IndexOf("terminal", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return font;
                }
            }
            return null;
        }

        private static void SetLayerRecursive(GameObject root, int layer)
        {
            if (root == null) return;
            root.layer = layer;
            for (int i = 0; i < root.transform.childCount; i++)
                SetLayerRecursive(root.transform.GetChild(i).gameObject, layer);
        }
    }
}
