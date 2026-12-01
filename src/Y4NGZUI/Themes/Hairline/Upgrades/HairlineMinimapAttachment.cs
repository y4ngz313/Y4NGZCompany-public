using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Y4NGZUI.Themes.Shared;

namespace Y4NGZUI.Themes.Hairline
{
    /// <summary>
    /// #1523 H5: Hairline's hold on Y4NGZUpgrades' Command Net minimap (<c>Y4NGZ_CommandNetMinimap</c>,
    /// sheet <c>35_hairline_minimap_ammo_tokens</c>). The root keeps its rect, CanvasGroup, boot squash and
    /// position; the radar texture and the markers keep their content.
    ///
    /// <para><b>Circular map.</b> <c>VanillaRadarTexture</c>, <c>TacticalMarkers</c> and
    /// <c>NavigationMarkers</c> move, in their order and with their rects, under the full-stretch
    /// <c>HairlineMinimapMask</c> (a procedural disc inscribed in the radar plus a <see cref="Mask"/>), so
    /// their rects stay the same and Command Net, which reaches them only through its own fields (never by
    /// name or parent), still projects markers into the marker layer's rect. Between the radar and the
    /// markers sits <c>HairlineMinimapGrid</c>: a crosshair and two range rings, clipped to the map.</para>
    ///
    /// <para><b>Chrome.</b> The root's square fill and the stock frame, corner ticks, grid, scanlines and
    /// vignette are turned off (ledger); <c>HairlineMinimapPanel</c> is the dark disc behind the map and
    /// <c>HairlineMinimapChrome</c> the Ink ring and twelve ticks (cardinals longer); it draws no caption.
    /// No north marker: the map is fixed but not north-up (see
    /// <see cref="HairlineUpgradesHudLook"/>). The boot line takes Ink through <see cref="HairlineVertexInk"/>,
    /// since Command Net rewrites its color every frame of the boot.</para>
    ///
    /// <para>No motion of its own: every cue returns 0 and Command Net keeps its boot animation. Dispose
    /// removes the chrome, moves the three children back to the root at their indices, drops the mask and
    /// rolls the ledger back.</para>
    ///
    /// <para>#1523 (N1): registers its root as the chat's minimap obstacle (<see cref="ChatCoverage"/>), so the
    /// Hairline chat lifts above the map while it shows; Dispose clears it.</para>
    /// </summary>
    internal sealed class HairlineMinimapAttachment : HudAttachmentBase
    {
        private sealed class Wrapped
        {
            internal readonly RectTransform Rect;
            internal readonly int Index;

            internal Wrapped(RectTransform rect, int index)
            {
                Rect = rect;
                Index = index;
            }
        }

        private readonly RectTransform _root;
        private readonly HudStockRestoreLedger _ledger = new HudStockRestoreLedger();
        private readonly List<Graphic> _hidden = new List<Graphic>();
        // Ascending original sibling index; Unwrap relies on the order.
        private readonly List<Wrapped> _wrapped = new List<Wrapped>(3);
        private RectTransform _mask;
        private RectTransform _panel;
        private RectTransform _grid;
        private RectTransform _chrome;
        private HairlineMinimapDialGraphic _panelDisc;
        private HairlineMinimapDialGraphic _maskDisc;
        private HairlineMinimapDialGraphic _rangeRings;
        private HairlineMinimapDialGraphic _dial;
        private Image _crossVertical;
        private Image _crossHorizontal;
        private HairlineVertexInk _bootInk;
        private bool _rootFillTracked;
        private float _inset;
        private float _appliedPixel = float.NaN;
        private int _failuresReported;

        private HairlineMinimapAttachment(RectTransform root)
        {
            _root = root;
            // HudAttachmentBase runs these in reverse: the chrome goes, the radar and marker layers move
            // back out of the mask, then the ledger hands the stock properties back.
            OnRestore(RestoreStock);
            OnRestore(Unwrap);
            OnRestore(RemoveChrome);
            // The color-preset polish leaves the map and its chrome to the theme until OnDisposed.
            UpgradesThemeCoverage.Register(root);
            // #1523 (N1): the chat lifts above the map while it is active.
            ChatCoverage.SetMinimapObstacle(root);
        }

        /// <summary>Attaches to <paramref name="root"/>; a failure part-way rolls back what it did and rethrows.</summary>
        internal static HairlineMinimapAttachment Attach(RectTransform root)
        {
            var attachment = new HairlineMinimapAttachment(root);
            try
            {
                attachment.Wrap();
                attachment.BuildChrome();
                attachment.ResolveParts();
                attachment.ApplyScale();
                attachment.ReportLedgerFailures();
            }
            catch
            {
                attachment.Dispose();
                throw;
            }

            return attachment;
        }

        /// <summary>Re-asserts the stock overrides (change-guarded), hides stock chrome made since attach and follows a canvas rescale.</summary>
        public override void Refresh()
        {
            if (IsDisposed || _root == null)
                return;

            _ledger.ReapplyAll();
            ResolveParts();
            ApplyScale();
            ReportLedgerFailures();
        }

        // The radar's inset is read once: Command Net builds the radar and both marker layers with it.
        private void Wrap()
        {
            Transform radar = _root.Find(HairlineUpgradesHudLook.MinimapRadar);
            if (radar is RectTransform radarRect)
            {
                Rect root = _root.rect;
                Rect map = radarRect.rect;
                _inset = HairlineUpgradesHudLook.MapInset(root.width, root.height, map.width, map.height);
            }

            for (int i = 0; i < _root.childCount; i++)
            {
                Transform child = _root.GetChild(i);
                switch (HairlineUpgradesHudLook.ClassifyMinimapChild(child.name))
                {
                    case HairlineMinimapPart.Radar:
                    case HairlineMinimapPart.TacticalMarkers:
                    case HairlineMinimapPart.NavigationMarkers:
                        if (child is RectTransform rect)
                            _wrapped.Add(new Wrapped(rect, i));
                        break;
                }
            }

            if (_wrapped.Count == 0)
            {
                UiPlugin.Log?.LogWarning(
                    $"[Y4NGZUI] Hairline minimap found no {HairlineUpgradesHudLook.MinimapRadar} under {HairlineUpgradesHudLook.MinimapRoot}; the map stays square.");
                return;
            }

            // Full stretch with no offsets: every moved child keeps the rect it had under the root.
            _mask = HairlineChrome.CreateRect(_root, HairlineUpgradesHudLook.MinimapMask);
            _mask.SetSiblingIndex(_wrapped[0].Index);
            _maskDisc = _mask.gameObject.AddComponent<HairlineMinimapDialGraphic>();
            _maskDisc.raycastTarget = false;
            Mask mask = _mask.gameObject.AddComponent<Mask>();
            mask.showMaskGraphic = false;

            for (int i = 0; i < _wrapped.Count; i++)
            {
                RectTransform child = _wrapped[i].Rect;
                child.SetParent(_mask, false);
                if (i == 0 && HairlineUpgradesHudLook.ClassifyMinimapChild(child.name) == HairlineMinimapPart.Radar)
                    BuildGrid();
            }
        }

        // The crosshair and range rings, right above the radar and under the markers.
        private void BuildGrid()
        {
            Color grid = HairlineUpgradesHudChrome.InkColor(HairlineUpgradesInk.Grid);
            _grid = HairlineChrome.CreateRect(_mask, HairlineUpgradesHudLook.MinimapGrid);
            _rangeRings = _grid.gameObject.AddComponent<HairlineMinimapDialGraphic>();
            _rangeRings.raycastTarget = false;
            _rangeRings.color = grid;
            _crossVertical = HairlineChrome.CreateLine(_grid, HairlineUpgradesHudLook.MinimapGrid + "V", grid,
                new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), Vector2.zero, Vector2.zero);
            _crossHorizontal = HairlineChrome.CreateLine(_grid, HairlineUpgradesHudLook.MinimapGrid + "H", grid,
                new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), Vector2.zero, Vector2.zero);
        }

        private void BuildChrome()
        {
            _panel = HairlineChrome.CreateRect(_root, HairlineUpgradesHudLook.MinimapPanel);
            _panel.SetAsFirstSibling();
            _panelDisc = _panel.gameObject.AddComponent<HairlineMinimapDialGraphic>();
            _panelDisc.raycastTarget = false;
            _panelDisc.color = HairlineUpgradesHudChrome.InkColor(HairlineUpgradesInk.Plate);

            _chrome = HairlineChrome.CreateRect(_root, HairlineUpgradesHudLook.MinimapChrome);
            _chrome.SetSiblingIndex(_mask != null ? _mask.GetSiblingIndex() + 1 : 1);
            RectTransform dial = HairlineChrome.CreateRect(_chrome, HairlineUpgradesHudLook.MinimapDial);
            _dial = dial.gameObject.AddComponent<HairlineMinimapDialGraphic>();
            _dial.raycastTarget = false;
            _dial.color = HairlineStyle.Ink;
        }

        // Strokes in 1080p pixels at the canvas the root sits on: the root's own scale is Command Net's boot squash.
        private void ApplyScale()
        {
            float pixel = HairlineChrome.LocalPer1080Px(_root.parent as RectTransform);
            if (pixel == _appliedPixel)
                return;
            _appliedPixel = pixel;

            float stroke = HairlineStyle.StrokePx * pixel;
            float gridStroke = HairlineUpgradesHudLook.GridStrokePx * pixel;
            float feather = HairlineUpgradesHudLook.FeatherPx * pixel;
            _panelDisc?.Configure(HairlineDialShape.Disc, _inset, 0f, feather, pixel);
            _maskDisc?.Configure(HairlineDialShape.Disc, _inset, 0f, 0f, pixel);
            _rangeRings?.Configure(HairlineDialShape.RangeRings, _inset, gridStroke, feather, pixel);
            _dial?.Configure(HairlineDialShape.Dial, _inset, stroke, feather, pixel);
            if (_crossVertical != null)
                _crossVertical.rectTransform.sizeDelta = new Vector2(gridStroke, -2f * _inset);
            if (_crossHorizontal != null)
                _crossHorizontal.rectTransform.sizeDelta = new Vector2(-2f * _inset, gridStroke);
        }

        private void ResolveParts()
        {
            if (!_rootFillTracked && _panelDisc != null)
            {
                Image fill = _root.GetComponent<Image>();
                if (fill != null)
                {
                    _rootFillTracked = true;
                    HairlineContractChrome.TrackDisabled(_ledger, fill);
                }
            }

            for (int i = 0; i < _root.childCount; i++)
            {
                Transform child = _root.GetChild(i);
                switch (HairlineUpgradesHudLook.ClassifyMinimapChild(child.name))
                {
                    case HairlineMinimapPart.StockChrome:
                        Graphic graphic = child.GetComponent<Graphic>();
                        if (graphic != null && !_hidden.Contains(graphic))
                        {
                            _hidden.Add(graphic);
                            HairlineContractChrome.TrackDisabled(_ledger, graphic);
                        }
                        break;

                    case HairlineMinimapPart.BootLine:
                        Graphic line = child.GetComponent<Graphic>();
                        if (_bootInk == null && line != null)
                        {
                            _bootInk = Own(line.gameObject.AddComponent<HairlineVertexInk>());
                            _bootInk.Ink = HairlineStyle.Ink;
                        }
                        break;
                }
            }
        }

        private void RemoveChrome()
        {
            HairlineContractChrome.DestroyDetached(_chrome);
            HairlineContractChrome.DestroyDetached(_panel);
            HairlineContractChrome.DestroyDetached(_grid);
            _chrome = null;
            _panel = null;
            _grid = null;
        }

        // Every child back on the root first and the mask gone, so the captured indices count consumer
        // children only; then ascending, so each lands where it was.
        private void Unwrap()
        {
            bool rootAlive = _root != null;
            for (int i = 0; i < _wrapped.Count; i++)
            {
                RectTransform child = _wrapped[i].Rect;
                if (rootAlive && child != null && child.parent != _root)
                    child.SetParent(_root, false);
            }

            HairlineContractChrome.DestroyDetached(_mask);
            _mask = null;
            if (!rootAlive)
                return;

            for (int i = 0; i < _wrapped.Count; i++)
            {
                RectTransform child = _wrapped[i].Rect;
                if (child != null && child.parent == _root)
                    child.SetSiblingIndex(Mathf.Min(_wrapped[i].Index, _root.childCount - 1));
            }
        }

        private void RestoreStock()
        {
            _ledger.RestoreAll();
            ReportLedgerFailures();
        }

        protected override void OnDisposed()
        {
            UpgradesThemeCoverage.Unregister(_root);
            ChatCoverage.ClearMinimapObstacle(_root);
        }

        private void ReportLedgerFailures() =>
            HairlineContractChrome.WarnLedgerFailures(_ledger, ref _failuresReported, "minimap");
    }
}
