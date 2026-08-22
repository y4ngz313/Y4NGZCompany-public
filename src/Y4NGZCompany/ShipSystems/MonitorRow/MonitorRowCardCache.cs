using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.UI;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZCompany.ShipSystems.Layout;
using Y4NGZCompany.ShipSystems.Power;
using Y4NGZCompany.ShipSystems.Rendering;

namespace Y4NGZCompany.ShipSystems.MonitorRow
{
    /// <summary>
    /// Event-driven LRU page renderer. The shared world-space canvas is enabled
    /// only around the one explicit render and is otherwise absent from Canvas
    /// rebuild passes. Tiles are positioned on measured face slots, so a page
    /// texture is only ever valid for the layout it was rendered against.
    ///
    /// The outline belongs to the page, not to the tile. One frame runs the
    /// width of the row with verticals only at its outer edges, so the row
    /// reads as a single instrument that the physical bezels interrupt rather
    /// than as four separately boxed screens.
    /// </summary>
    internal sealed class MonitorRowCardCache
    {
        /// <summary>
        /// Re-justified for the alert-belt round (Company#364). The cap exists
        /// to stop the LRU thrashing, because an evicted page is re-rendered
        /// and a re-render is the one cost this row cannot afford.
        ///
        /// Worst case is the surface during a Congregation escalation with a
        /// saboteur at the battery: crew pages 2, and a page-wide entry render
        /// plus a ring-tiling render for each of the objective, DANGER and
        /// escalation belts, which is 6. Seraphim is an entry render plus its
        /// six pooled variants, which is 7 rather than 8 — the first pooled
        /// variant is the ring-tiling render, because the entry sweep has to
        /// land on exactly the tile that replaces it. Then the touchdown page,
        /// the battery-critical page, and the landing wipe's two still resident
        /// from descent. That is 19. Orbit's save page, crew page and the two
        /// quota-presentation pages can still be resident behind it, which is 23.
        ///
        /// 28 leaves headroom for one more belt variant without a re-tune. At
        /// 832x192x4 bytes a page is 639KB and a belt tile 540KB, so the cap is
        /// about 17MB of render textures against roughly 7MB before.
        /// </summary>
        private const int MaxEntries = 28;
        private const int RenderLayer = 5;
        private const int MaxTiles = 8;
        private const float FrameInset = 5f;
        private const float FrameThickness = 3f;
        private const int MaxWipePeriods = 4;
        private const float RibbonHeight = 26f;
        private const float RibbonInset = 22f;

        private readonly Dictionary<string, CacheEntry> _entries = new Dictionary<string, CacheEntry>();
        private readonly LinkedList<string> _lru = new LinkedList<string>();
        private readonly Queue<MonitorRowCard> _pending = new Queue<MonitorRowCard>();
        private readonly HashSet<string> _pendingKeys = new HashSet<string>();
        private readonly HashSet<string> _failedKeys = new HashSet<string>();
        private readonly List<TileView> _tileViews = new List<TileView>(MaxTiles);
        private readonly List<WipeView> _wipeViews = new List<WipeView>(MaxWipePeriods);
        private readonly Dictionary<string, Texture2D> _hazardTextures =
            new Dictionary<string, Texture2D>();

        private GameObject _root;
        private Camera _camera;
        private Canvas _canvas;
        private RectTransform _canvasRect;
        private Image _background;
        private RectTransform _frameRect;
        private Image[] _frame;
        private bool _loggedRenderFailure;

        internal long RenderCount { get; private set; }
        internal bool HasPendingRender => _pending.Count > 0;

        internal Texture Request(MonitorRowCard card)
        {
            if (card == null || string.IsNullOrEmpty(card.Key))
                return null;

            if (_entries.TryGetValue(card.Key, out CacheEntry entry))
            {
                if (entry.Texture != null && entry.Texture.IsCreated())
                {
                    Touch(entry);
                    return entry.Texture;
                }

                if (entry.Node.List != null)
                    _lru.Remove(entry.Node);
                _entries.Remove(card.Key);
                DestroyTexture(entry.Texture);
            }

            if (_failedKeys.Contains(card.Key))
                return null;
            if (_pendingKeys.Add(card.Key))
                _pending.Enqueue(card);
            return null;
        }

        internal bool RenderOneQueued()
        {
            if (_pending.Count == 0)
                return false;

            MonitorRowCard card = _pending.Dequeue();
            _pendingKeys.Remove(card.Key);
            if (_entries.ContainsKey(card.Key))
                return false;

            EnsureRig();
            int width = Mathf.Clamp(card.Width, 64, MonitorRowStrip.VisibleWidthPixels);
            RenderTexture target = new RenderTexture(
                width,
                MonitorRowStrip.HeightPixels,
                0,
                RenderTextureFormat.ARGB32)
            {
                name = "LGUShipSystems_MonitorRowCard_" + Math.Abs(card.Key.GetHashCode()),
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                antiAliasing = 1,
                useMipMap = false,
                autoGenerateMips = false
            };
            if (!target.Create())
            {
                _failedKeys.Add(card.Key);
                DestroyTexture(target);
                if (!_loggedRenderFailure)
                {
                    _loggedRenderFailure = true;
                    ShipSystemsBootstrap.Log.LogWarning(
                        "[LGUShipSystems.MonitorRow] Card render failed closed: RenderTexture.Create() failed.");
                }
                return false;
            }

            Configure(card, width);
            _camera.aspect = width / (float)MonitorRowStrip.HeightPixels;
            _camera.targetTexture = target;
            _canvas.enabled = true;
            bool rendered = false;
            Exception renderError = null;
            try
            {
                Canvas.ForceUpdateCanvases();
                ForceVisibleTextMeshes();
                _camera.Render();
                RenderCount++;
                rendered = true;
            }
            catch (Exception ex)
            {
                renderError = ex;
            }
            finally
            {
                _canvas.enabled = false;
            }

            if (!rendered)
            {
                _failedKeys.Add(card.Key);
                DestroyTexture(target);
                if (!_loggedRenderFailure)
                {
                    _loggedRenderFailure = true;
                    ShipSystemsBootstrap.Log.LogWarning(
                        "[LGUShipSystems.MonitorRow] Card render failed closed: " +
                        (renderError?.Message ?? "unknown render failure") + ".");
                }
                return false;
            }

            LinkedListNode<string> node = _lru.AddFirst(card.Key);
            _entries[card.Key] = new CacheEntry(card.Key, target, node);
            EvictIfNeeded();
            return true;
        }

        /// <summary>
        /// Runs on the manual-render path only, between the canvas rebuild and
        /// the one camera render: a card is rendered once and cached, so text
        /// that has not regenerated its mesh by that single frame stays soft
        /// for the life of the entry.
        /// </summary>
        private void ForceVisibleTextMeshes()
        {
            for (int i = 0; i < _tileViews.Count; i++)
            {
                TileView tile = _tileViews[i];
                if (tile?.Root == null || !tile.Root.activeSelf)
                    continue;
                if (tile.Label != null) tile.Label.ForceMeshUpdate(true, true);
                if (tile.Value != null) tile.Value.ForceMeshUpdate(true, true);
            }

            for (int i = 0; i < _wipeViews.Count; i++)
            {
                WipeView wipe = _wipeViews[i];
                if (wipe?.Root == null || !wipe.Root.activeSelf)
                    continue;
                if (wipe.Headline != null) wipe.Headline.ForceMeshUpdate(true, true);
            }
        }

        internal void InvalidateAll()
        {
            foreach (CacheEntry entry in _entries.Values)
                DestroyTexture(entry.Texture);
            _entries.Clear();
            _lru.Clear();
            _pending.Clear();
            _pendingKeys.Clear();
            _failedKeys.Clear();
        }

        internal void Destroy()
        {
            InvalidateAll();
            if (_root != null) UnityEngine.Object.Destroy(_root);
            foreach (Texture2D hazard in _hazardTextures.Values)
            {
                if (hazard != null) UnityEngine.Object.Destroy(hazard);
            }
            _hazardTextures.Clear();
            _root = null;
            _camera = null;
            _canvas = null;
            _canvasRect = null;
            _background = null;
            _frameRect = null;
            _frame = null;
            _tileViews.Clear();
            _wipeViews.Clear();
        }

        private void EnsureRig()
        {
            if (_root != null)
                return;

            _root = new GameObject("LGUShipSystems_MonitorRowCardRig");
            UnityEngine.Object.DontDestroyOnLoad(_root);
            _root.transform.position = new Vector3(
                OffscreenRigParking.SlotX(OffscreenRigSlot.MonitorRowCard),
                OffscreenRigParking.ParkingHeight,
                0f);
            if (!OffscreenRigParking.Fits(
                    MonitorRowStrip.VisibleWidthPixels * 0.5f,
                    MonitorRowStrip.HeightPixels * 0.5f))
            {
                ShipSystemsBootstrap.Log.LogWarning(
                    "[LGUShipSystems.MonitorRow] Page rig exceeds its parking slot; " +
                    "it may be captured by a neighbouring rig's camera.");
            }

            GameObject cameraRoot = new GameObject("MonitorRowCardCamera");
            cameraRoot.transform.SetParent(_root.transform, false);
            cameraRoot.transform.localPosition = new Vector3(0f, 0f, -10f);
            _camera = cameraRoot.AddComponent<Camera>();
            _camera.enabled = false;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = ShipUiTheme.MonitorBackground;
            _camera.orthographic = true;
            _camera.orthographicSize = MonitorRowStrip.HeightPixels * 0.5f;
            _camera.nearClipPlane = 0.1f;
            _camera.farClipPlane = 30f;
            _camera.cullingMask = 1 << RenderLayer;

            // Manually driven (enabled = false, rendered via explicit Camera.Render()
            // calls). Under HDRP a camera without HDAdditionalCameraData cannot resolve
            // into its assigned RenderTexture and instead stomps the backbuffer with its
            // clear color. Mirrors ShipTurretController.Core.cs's manual-camera pattern.
            HDAdditionalCameraData hdrp = cameraRoot.AddComponent<HDAdditionalCameraData>();
            hdrp.clearColorMode = HDAdditionalCameraData.ClearColorMode.Color;
            hdrp.backgroundColorHDR = _camera.backgroundColor;
            hdrp.volumeLayerMask = 0;
            hdrp.customRenderingSettings = true;
            ref FrameSettings frameSettings = ref hdrp.renderingPathCustomFrameSettings;
            ref FrameSettingsOverrideMask overrideMask = ref hdrp.renderingPathCustomFrameSettingsOverrideMask;
            DisableFrameSetting(ref frameSettings, ref overrideMask, FrameSettingsField.Postprocess);
            DisableFrameSetting(ref frameSettings, ref overrideMask, FrameSettingsField.CustomPostProcess);
            DisableFrameSetting(ref frameSettings, ref overrideMask, FrameSettingsField.AfterPostprocess);
            DisableFrameSetting(ref frameSettings, ref overrideMask, FrameSettingsField.ExposureControl);
            DisableFrameSetting(ref frameSettings, ref overrideMask, FrameSettingsField.Volumetrics);

            GameObject canvasRoot = new GameObject("MonitorRowCardCanvas", typeof(RectTransform));
            canvasRoot.transform.SetParent(_root.transform, false);
            _canvasRect = canvasRoot.GetComponent<RectTransform>();
            _canvasRect.sizeDelta = new Vector2(
                MonitorRowStrip.VisibleWidthPixels,
                MonitorRowStrip.HeightPixels);
            _canvas = canvasRoot.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.WorldSpace;
            _canvas.worldCamera = _camera;
            _background = canvasRoot.AddComponent<Image>();

            // Created before the tile views so tile content draws over it.
            GameObject frameRoot = new GameObject("PageFrame", typeof(RectTransform));
            frameRoot.transform.SetParent(_canvasRect, false);
            _frameRect = frameRoot.GetComponent<RectTransform>();
            _frameRect.anchorMin = _frameRect.anchorMax = new Vector2(0.5f, 0.5f);
            _frameRect.pivot = new Vector2(0.5f, 0.5f);
            _frame = new[]
            {
                CreateEdge(_frameRect, "FrameTop", FrameEdge.Top),
                CreateEdge(_frameRect, "FrameBottom", FrameEdge.Bottom),
                CreateEdge(_frameRect, "FrameLeft", FrameEdge.Left),
                CreateEdge(_frameRect, "FrameRight", FrameEdge.Right)
            };

            SetLayerRecursive(_root, RenderLayer);
            _canvas.enabled = false;
        }

        private void EnsureTileViews(int count)
        {
            while (_tileViews.Count < count && _tileViews.Count < MaxTiles)
            {
                TileView view = TileView.Create(_canvasRect, "Tile" + (_tileViews.Count + 1));
                SetLayerRecursive(view.Root, RenderLayer);
                _tileViews.Add(view);
            }
        }

        private void Configure(MonitorRowCard card, int width)
        {
            _canvasRect.sizeDelta = new Vector2(width, MonitorRowStrip.HeightPixels);
            _background.color = ShipUiTheme.MonitorBackground;

            // The wipe is the whole page: no tiles, no outline, nothing behind it.
            bool wipe = card.WipeHeadline != null;
            if (_frameRect != null)
                _frameRect.gameObject.SetActive(!wipe);
            ConfigureWipe(card, width, wipe);
            if (wipe)
            {
                for (int i = 0; i < _tileViews.Count; i++)
                    _tileViews[i].Root.SetActive(false);
                return;
            }

            ConfigureFrame(card, width);

            int count = Mathf.Min(card.Tiles.Count, MaxTiles);
            EnsureTileViews(count);
            for (int i = 0; i < _tileViews.Count; i++)
            {
                bool visible = i < count;
                _tileViews[i].Root.SetActive(visible);
                if (!visible) continue;

                ResolveSlot(card, i, count, width, out float centerX, out float slotWidth);
                _tileViews[i].Configure(
                    card.Tiles[i],
                    centerX,
                    slotWidth,
                    ColorFor(card.Tiles[i].Semantic));
            }
        }

        /// <summary>
        /// Lays out whole periods of the wipe from the page's left edge. The
        /// page-wide render and the ring-tiling render therefore place the
        /// composition identically, which is what makes the handover from the
        /// entry sweep into the running belt invisible.
        /// </summary>
        private void ConfigureWipe(MonitorRowCard card, int width, bool active)
        {
            if (!active)
            {
                for (int i = 0; i < _wipeViews.Count; i++)
                    _wipeViews[i].Root.SetActive(false);
                return;
            }

            int period = Mathf.Max(1, MonitorRowStrip.BeltTileWidthPixels);
            int needed = Mathf.Clamp(
                Mathf.CeilToInt(width / (float)period),
                1,
                MaxWipePeriods);
            EnsureWipeViews(needed);

            // Ribbon and headline colour belong to the belt, not to the cache.
            // Sharing them across belts is what would let a red DANGER and a
            // blue objective collide on one texture.
            MonitorRowBeltStyle style = card.BeltStyle;
            Texture hazard = style.HasRibbon
                ? EnsureHazardTexture(style.RibbonStripe, style.RibbonGap, card.BeltBand)
                : null;
            for (int i = 0; i < _wipeViews.Count; i++)
            {
                bool visible = i < needed;
                _wipeViews[i].Root.SetActive(visible);
                if (!visible) continue;
                _wipeViews[i].Configure(
                    i,
                    period,
                    card.WipeHeadline,
                    style.Headline,
                    hazard,
                    Mathf.Max(1, card.BeltBand.Period));
            }
        }

        private void EnsureWipeViews(int count)
        {
            while (_wipeViews.Count < count && _wipeViews.Count < MaxWipePeriods)
            {
                WipeView view = WipeView.Create(_canvasRect, "Wipe" + (_wipeViews.Count + 1));
                SetLayerRecursive(view.Root, RenderLayer);
                _wipeViews.Add(view);
            }
        }

        /// <summary>
        /// Diagonal hazard stripes whose horizontal period divides the belt
        /// tile exactly, so the ribbon crosses the seam between two tiles
        /// without a visible step.
        /// </summary>
        private Texture2D EnsureHazardTexture(
            Color32 stripe,
            Color32 gap,
            MonitorRowHazardBand band)
        {
            int size = Mathf.Max(2, band.Period);
            int stripeWidth = Mathf.Clamp(band.StripePixels, 1, size - 1);
            string key = MonitorRowRingMath.DescribeBelt(
                "ribbon",
                size,
                MonitorRowRingMath.PackRgba(stripe.r, stripe.g, stripe.b, stripe.a),
                MonitorRowRingMath.PackRgba(gap.r, gap.g, gap.b, gap.a),
                0u,
                band);
            if (_hazardTextures.TryGetValue(key, out Texture2D existing) && existing != null)
                return existing;

            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false)
            {
                name = "LGUShipSystems_MonitorRowHazard",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Repeat
            };

            Color32[] pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                    pixels[y * size + x] = ((x + y) % size) < stripeWidth ? stripe : gap;
            }
            texture.SetPixels32(pixels);
            texture.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            _hazardTextures[key] = texture;
            return texture;
        }

        /// <summary>
        /// One outline for the whole page. It is laid out across the measured
        /// slots rather than per tile, so its top and bottom rules run from the
        /// first screen to the last and only the bezels break them.
        /// </summary>
        private void ConfigureFrame(MonitorRowCard card, int width)
        {
            if (_frameRect == null || _frame == null)
                return;

            MonitorRowFrameSpan span = MonitorRowRingMath.ComputeRowFrame(card.Slots, width);
            _frameRect.anchoredPosition = new Vector2(
                span.X + span.Width * 0.5f - width * 0.5f,
                0f);
            _frameRect.sizeDelta = new Vector2(span.Width, MonitorRowStrip.HeightPixels);

            Color color = ColorFor(card.Semantic);
            Color edge = new Color(color.r, color.g, color.b, color.a * 0.85f);
            for (int i = 0; i < _frame.Length; i++)
            {
                if (_frame[i] != null)
                    _frame[i].color = edge;
            }
        }

        /// <summary>
        /// Measured face slots are authoritative. Even division is only a
        /// fallback for a page built before the layout was known.
        /// </summary>
        private static void ResolveSlot(
            MonitorRowCard card,
            int index,
            int count,
            int width,
            out float centerX,
            out float slotWidth)
        {
            if (card.Slots != null && index < card.Slots.Length && card.Slots[index].Width > 0)
            {
                MonitorRowFaceSlot slot = card.Slots[index];
                slotWidth = slot.Width;
                centerX = slot.X + slot.Width * 0.5f - width * 0.5f;
                return;
            }

            slotWidth = width / (float)Mathf.Max(1, count);
            centerX = (index + 0.5f) * slotWidth - width * 0.5f;
        }

        /// <summary>
        /// Normal content carries the flight state, which is what makes the row
        /// agree with the quota, deadline and fuel faces beside it. The other
        /// semantics are warnings about a specific tile rather than about the
        /// flight, so they still outrank it and keep their own colour.
        /// </summary>
        private static Color ColorFor(MonitorRowCardSemantic semantic)
        {
            switch (semantic)
            {
                case MonitorRowCardSemantic.Muted: return UiTheme.Muted;
                case MonitorRowCardSemantic.Warning: return UiTheme.Warning;
                case MonitorRowCardSemantic.Danger: return UiTheme.Danger;
                default: return ShipFlightState.Accent;
            }
        }

        private void Touch(CacheEntry entry)
        {
            if (entry.Node.List == null || entry.Node == _lru.First)
                return;
            _lru.Remove(entry.Node);
            _lru.AddFirst(entry.Node);
        }

        private void EvictIfNeeded()
        {
            while (_entries.Count > MaxEntries && _lru.Last != null)
            {
                string key = _lru.Last.Value;
                _lru.RemoveLast();
                if (_entries.TryGetValue(key, out CacheEntry entry))
                    DestroyTexture(entry.Texture);
                _entries.Remove(key);
            }
        }

        private void DestroyTexture(RenderTexture texture)
        {
            if (texture == null) return;
            if (_camera != null && _camera.targetTexture == texture)
                _camera.targetTexture = null;
            if (texture.IsCreated()) texture.Release();
            UnityEngine.Object.Destroy(texture);
        }

        private static void DisableFrameSetting(
            ref FrameSettings frameSettings,
            ref FrameSettingsOverrideMask overrideMask,
            FrameSettingsField field)
        {
            frameSettings.SetEnabled(field, false);
            overrideMask.mask[(uint)field] = true;
        }

        private static void SetLayerRecursive(GameObject root, int layer)
        {
            if (root == null) return;
            root.layer = layer;
            for (int i = 0; i < root.transform.childCount; i++)
                SetLayerRecursive(root.transform.GetChild(i).gameObject, layer);
        }

        private static RawImage CreateRawImage(RectTransform parent, string name)
        {
            GameObject root = new GameObject(name, typeof(RectTransform));
            root.transform.SetParent(parent, false);
            RawImage image = root.AddComponent<RawImage>();
            image.raycastTarget = false;
            return image;
        }

        private static TextMeshProUGUI CreateText(
            RectTransform parent,
            string name,
            float size,
            FontStyles style,
            TextAlignmentOptions alignment)
        {
            GameObject root = new GameObject(name, typeof(RectTransform));
            root.transform.SetParent(parent, false);
            TextMeshProUGUI text = root.AddComponent<TextMeshProUGUI>();
            text.fontSize = size;
            text.fontStyle = style;
            text.alignment = alignment;
            ShipPowerDisplay.AssignVanillaFont(text);
            text.enableWordWrapping = false;
            text.overflowMode = TextOverflowModes.Ellipsis;
            text.raycastTarget = false;
            return text;
        }

        private enum FrameEdge
        {
            Top,
            Bottom,
            Left,
            Right
        }

        /// <summary>
        /// One period of the travelling wipe: a letter-spaced headline with a
        /// hazard ribbon above and below it. All three sit in one rect, so they
        /// travel together as a single composition rather than as three things
        /// that happen to move at the same speed.
        /// </summary>
        private sealed class WipeView
        {
            internal GameObject Root;
            internal RectTransform Rect;
            internal RawImage RibbonTop;
            internal RawImage RibbonBottom;
            internal TextMeshProUGUI Headline;

            internal static WipeView Create(RectTransform parent, string name)
            {
                WipeView view = new WipeView();
                view.Root = new GameObject(name, typeof(RectTransform));
                view.Root.transform.SetParent(parent, false);
                view.Rect = view.Root.GetComponent<RectTransform>();

                // Anchored to the page's left edge rather than its centre: the
                // belt is rendered at two widths and both must place the
                // composition at the same pixels.
                view.Rect.anchorMin = view.Rect.anchorMax = new Vector2(0f, 0.5f);
                view.Rect.pivot = new Vector2(0f, 0.5f);

                view.RibbonTop = CreateRawImage(view.Rect, "RibbonTop");
                RectTransform top = view.RibbonTop.rectTransform;
                top.anchorMin = new Vector2(0f, 1f);
                top.anchorMax = new Vector2(1f, 1f);
                top.pivot = new Vector2(0.5f, 1f);
                top.sizeDelta = new Vector2(0f, RibbonHeight);
                top.anchoredPosition = new Vector2(0f, -RibbonInset);

                view.RibbonBottom = CreateRawImage(view.Rect, "RibbonBottom");
                RectTransform bottom = view.RibbonBottom.rectTransform;
                bottom.anchorMin = new Vector2(0f, 0f);
                bottom.anchorMax = new Vector2(1f, 0f);
                bottom.pivot = new Vector2(0.5f, 0f);
                bottom.sizeDelta = new Vector2(0f, RibbonHeight);
                bottom.anchoredPosition = new Vector2(0f, RibbonInset);

                view.Headline = CreateText(
                    view.Rect,
                    "Headline",
                    54f,
                    FontStyles.Bold,
                    TextAlignmentOptions.Center);
                RectTransform headline = view.Headline.rectTransform;
                headline.anchorMin = Vector2.zero;
                headline.anchorMax = Vector2.one;
                headline.pivot = new Vector2(0.5f, 0.5f);
                headline.offsetMin = new Vector2(0f, RibbonInset + RibbonHeight);
                headline.offsetMax = new Vector2(0f, -(RibbonInset + RibbonHeight));
                view.Headline.characterSpacing = 14f;
                view.Headline.enableAutoSizing = true;
                view.Headline.fontSizeMin = 26f;
                view.Headline.fontSizeMax = 58f;
                return view;
            }

            internal void Configure(
                int index,
                int period,
                string headline,
                Color color,
                Texture hazard,
                int bandPeriod)
            {
                Rect.anchoredPosition = new Vector2(index * period, 0f);
                Rect.sizeDelta = new Vector2(period, MonitorRowStrip.HeightPixels);

                float repeats = period / (float)Mathf.Max(1, bandPeriod);
                ConfigureRibbon(RibbonTop, hazard, repeats);
                ConfigureRibbon(RibbonBottom, hazard, repeats);

                // A belt with no ribbon is its own graphic and gets the whole
                // height, rather than a band of dead space where the ribbon
                // would have been.
                float inset = hazard != null ? RibbonInset + RibbonHeight : 0f;
                RectTransform headlineRect = Headline.rectTransform;
                headlineRect.offsetMin = new Vector2(0f, inset);
                headlineRect.offsetMax = new Vector2(0f, -inset);

                Headline.text = headline ?? string.Empty;
                Headline.color = color;
            }

            private static void ConfigureRibbon(RawImage image, Texture hazard, float repeats)
            {
                if (image == null)
                    return;
                image.texture = hazard;
                image.color = Color.white;
                image.uvRect = new Rect(0f, 0f, repeats, 1f);
                image.enabled = hazard != null;
            }
        }

        /// <summary>
        /// Anchor-stretched so the top and bottom rules follow whatever width
        /// the row turns out to be, and the verticals stay on its outer edges.
        /// </summary>
        private static Image CreateEdge(RectTransform parent, string name, FrameEdge edge)
        {
            GameObject root = new GameObject(name, typeof(RectTransform));
            root.transform.SetParent(parent, false);
            Image image = root.AddComponent<Image>();
            image.raycastTarget = false;

            RectTransform rect = image.rectTransform;
            float inner = -2f * FrameInset;
            switch (edge)
            {
                case FrameEdge.Top:
                    rect.anchorMin = new Vector2(0f, 1f);
                    rect.anchorMax = new Vector2(1f, 1f);
                    rect.pivot = new Vector2(0.5f, 1f);
                    rect.sizeDelta = new Vector2(inner, FrameThickness);
                    rect.anchoredPosition = new Vector2(0f, -FrameInset);
                    break;
                case FrameEdge.Bottom:
                    rect.anchorMin = new Vector2(0f, 0f);
                    rect.anchorMax = new Vector2(1f, 0f);
                    rect.pivot = new Vector2(0.5f, 0f);
                    rect.sizeDelta = new Vector2(inner, FrameThickness);
                    rect.anchoredPosition = new Vector2(0f, FrameInset);
                    break;
                case FrameEdge.Left:
                    rect.anchorMin = new Vector2(0f, 0f);
                    rect.anchorMax = new Vector2(0f, 1f);
                    rect.pivot = new Vector2(0f, 0.5f);
                    rect.sizeDelta = new Vector2(FrameThickness, inner);
                    rect.anchoredPosition = new Vector2(FrameInset, 0f);
                    break;
                default:
                    rect.anchorMin = new Vector2(1f, 0f);
                    rect.anchorMax = new Vector2(1f, 1f);
                    rect.pivot = new Vector2(1f, 0.5f);
                    rect.sizeDelta = new Vector2(FrameThickness, inner);
                    rect.anchoredPosition = new Vector2(-FrameInset, 0f);
                    break;
            }
            return image;
        }

        private sealed class CacheEntry
        {
            internal CacheEntry(string key, RenderTexture texture, LinkedListNode<string> node)
            {
                Key = key;
                Texture = texture;
                Node = node;
            }

            internal string Key { get; }
            internal RenderTexture Texture { get; }
            internal LinkedListNode<string> Node { get; }
        }

        /// <summary>
        /// One physical screen's content. The tile carries no outline of its
        /// own: boxing each screen is exactly what made the row read as four
        /// separate instruments, so the page owns the only frame and the tile
        /// keeps just its header rule and value.
        /// </summary>
        private sealed class TileView
        {
            private const float ContentInset = 14f;
            private const float HeaderHeight = 30f;

            internal GameObject Root;
            internal RectTransform Rect;
            internal RawImage Icon;
            internal TextMeshProUGUI Label;
            internal TextMeshProUGUI Value;
            internal Image HeaderRule;

            internal static TileView Create(RectTransform parent, string name)
            {
                TileView view = new TileView();
                view.Root = new GameObject(name, typeof(RectTransform));
                view.Root.transform.SetParent(parent, false);
                view.Rect = view.Root.GetComponent<RectTransform>();
                view.Rect.anchorMin = view.Rect.anchorMax = new Vector2(0.5f, 0.5f);
                view.Rect.pivot = new Vector2(0.5f, 0.5f);

                view.Icon = CreateRawImage(view.Rect, "Icon");
                RectTransform iconRect = view.Icon.rectTransform;
                iconRect.anchorMin = iconRect.anchorMax = new Vector2(0f, 1f);
                iconRect.pivot = new Vector2(0f, 1f);
                iconRect.anchoredPosition = new Vector2(ContentInset, -ContentInset - 2f);
                iconRect.sizeDelta = new Vector2(24f, 24f);

                view.Label = CreateText(view.Rect, "Label", 20f, FontStyles.Bold, TextAlignmentOptions.Left);
                SetTopRect(
                    view.Label.rectTransform,
                    ContentInset + 30f,
                    -ContentInset,
                    ContentInset,
                    HeaderHeight);

                GameObject rule = new GameObject("HeaderRule", typeof(RectTransform));
                rule.transform.SetParent(view.Rect, false);
                view.HeaderRule = rule.AddComponent<Image>();
                view.HeaderRule.raycastTarget = false;
                SetTopRect(
                    view.HeaderRule.rectTransform,
                    ContentInset,
                    -ContentInset,
                    ContentInset + HeaderHeight,
                    2f);

                view.Value = CreateText(view.Rect, "Value", 46f, FontStyles.Bold, TextAlignmentOptions.Center);
                SetTopRect(
                    view.Value.rectTransform,
                    ContentInset - 4f,
                    -(ContentInset - 4f),
                    ContentInset + HeaderHeight + 8f,
                    MonitorRowStrip.HeightPixels - (ContentInset * 2f) - HeaderHeight - 8f);
                view.Value.enableAutoSizing = true;
                view.Value.fontSizeMin = 22f;
                view.Value.fontSizeMax = 52f;
                view.Value.enableWordWrapping = true;
                view.Value.overflowMode = TextOverflowModes.Truncate;
                return view;
            }

            internal void Configure(MonitorRowTile tile, float x, float width, Color color)
            {
                Rect.anchoredPosition = new Vector2(x, 0f);
                Rect.sizeDelta = new Vector2(width, MonitorRowStrip.HeightPixels);

                Icon.texture = tile.Icon;
                Icon.color = color;
                Icon.enabled = tile.Icon != null;

                string label = (tile.Label ?? string.Empty).ToUpperInvariant();
                Label.text = label;
                Label.color = color;
                Value.text = tile.Value ?? string.Empty;
                Value.color = color;

                bool hasHeader = label.Length > 0 || tile.Icon != null;
                HeaderRule.enabled = hasHeader;
                HeaderRule.color = new Color(color.r, color.g, color.b, color.a * 0.7f);
            }

            /// <summary>
            /// Places a horizontally stretched rect a fixed distance below the
            /// tile's top edge. Anchoring from the top keeps the header band
            /// and the value block stable whatever width a slot happens to be.
            /// </summary>
            private static void SetTopRect(
                RectTransform rect,
                float left,
                float right,
                float topOffset,
                float height)
            {
                rect.anchorMin = new Vector2(0f, 1f);
                rect.anchorMax = new Vector2(1f, 1f);
                rect.pivot = new Vector2(0.5f, 1f);
                rect.sizeDelta = new Vector2(right - left, Mathf.Max(1f, height));
                rect.anchoredPosition = new Vector2((left + right) * 0.5f, -topOffset);
            }
        }
    }
}
