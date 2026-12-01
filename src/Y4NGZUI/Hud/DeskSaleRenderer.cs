using System;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI.Themes.Immersive;
using VanillaHudCanvasHost = Y4NGZ.Compatibility.VanillaHudCanvasHost;

namespace Y4NGZUI
{
    /// <summary>
    /// The desk-sale receipt over the stock rewards screen. A theme draws its chrome (#1523 H2);
    /// unthemed (no renderer, or one that failed to attach) it draws none of its own (#1523 T2): white
    /// texts at the authored sizes, the default heading and one item column.
    /// </summary>
    internal sealed class DeskSaleRenderer : MonoBehaviour
    {
        private const string ReceiptTitle = "COMPANY RECEIPT";
        private const float Width = 590f;
        private const float Height = 430f;
        private const float ListHeight = 274f;
        internal HUDManager Hud { get; private set; }
        private GameplayHudHost _host;
        private TMP_Text _stockList;
        private TMP_Text _stockTotal;
        private Animator _stockAnimator;
        private CanvasGroup _group;
        private RectTransform _rect;
        private TMP_Text _header;
        private TMP_Text _items;
        private TMP_Text _total;
        private TMP_Text _scrollLabel;
        private RectTransform _viewport;
        private CanvasGroup[] _stockGroups = Array.Empty<CanvasGroup>();
        private CanvasGroup[] _stockAncestors = Array.Empty<CanvasGroup>();
        private CanvasGroup[] _customAncestors = Array.Empty<CanvasGroup>();
        private DeskSaleStockClaims<CanvasGroup> _claims;
        private DeskSaleReceipt _paintedReceipt;
        private float _ratio = -1f;
        private float _overflow;
        private bool _viable;
        private bool _stopped;
        // #1523 (H2): the theme's hold on the receipt, and its cue.
        private readonly HudSurfaceSlot _themeSlot = new HudSurfaceSlot(HudSurface.DeskSale);
        private bool _themeBound;
        private readonly DeskSaleCueGate _cues = new DeskSaleCueGate();
        // #1523 (G3d): the typed view of a theme's DeskSale prefab, when the slot attached one; the bare texts
        // are then not drawn.
        private IHudDeskSaleView _view;
        // #1523 (T2): whether the unthemed receipt already has its bare style (white texts, authored sizes).
        private bool _bare;

        internal void Initialize(HUDManager hud, GameplayHudHost host)
        {
            Hud = hud;
            _host = host;
            _rect = (RectTransform)transform;
            _group = GetComponent<CanvasGroup>();
            _group.alpha = 0f;
            _group.interactable = false;
            _group.blocksRaycasts = false;
            _rect.anchorMin = _rect.anchorMax = new Vector2(0.5f, 0.5f);
            _rect.pivot = new Vector2(0.5f, 0.5f);
            _rect.sizeDelta = new Vector2(Width, Height);
            _customAncestors = GetComponentsInParent<CanvasGroup>(true);
            if (hud.moneyRewardsListText == null || hud.moneyRewardsTotalText == null
                || hud.moneyRewardsAnimator == null || hud.moneyRewardsListText.font == null)
                return;
            _stockList = hud.moneyRewardsListText;
            _stockTotal = hud.moneyRewardsTotalText;
            _stockAnimator = hud.moneyRewardsAnimator;
            _stockAncestors = hud.moneyRewardsTotalText.GetComponentsInParent<CanvasGroup>(true);
            TMP_FontAsset font = hud.moneyRewardsListText.font;
            _header = MakeText("Heading", _rect, font, 20, 8, Width - 40, 38);
            _viewport = MakeRect("ItemsViewport", _rect, 20, 70, Width - 40, ListHeight);
            _viewport.gameObject.AddComponent<RectMask2D>();
            _items = MakeText("Items", _viewport, font, 0, 0, Width - 40, ListHeight);
            _total = MakeText("Total", _rect, font, 20, 367, Width - 40, 40);
            _scrollLabel = MakeText("ScrollIndicator", _rect, font, 20, 49, Width - 40, 20);
            VanillaHudCanvasHost.SetLayerRecursively(gameObject, host.SourceCanvas.gameObject.layer);
            _viable = BuildStockClaims();
            GameplayHudHost.LayoutChanged += OnLayoutChanged;
            Refresh();
        }

        private bool BuildStockClaims()
        {
            Transform root = Hud.moneyRewardsAnimator.transform;
            Graphic[] graphics = root.GetComponentsInChildren<Graphic>(true);
            var targets = new List<GameObject>();
            var scope = new List<object>();
            bool foundList = false;
            bool foundTotal = false;
            for (int i = 0; i < graphics.Length; i++)
            {
                Graphic graphic = graphics[i];
                // RewardsScreen's verified children are TMP + Image sale chrome, including the
                // scrolling viewport/backing. Do not touch an animator or an injected 3D/art surface.
                if (!(graphic is TMP_Text) && !(graphic is Image))
                    return false;
                GameObject target = graphic.gameObject;
                if (target.transform == root || target.GetComponent<CanvasGroup>() != null
                    || target.GetComponentInChildren<Animator>(true) != null)
                    return false;
                foundList |= graphic == Hud.moneyRewardsListText;
                foundTotal |= graphic == Hud.moneyRewardsTotalText;
                if (!targets.Contains(target))
                    targets.Add(target);
                scope.Add(graphic);
            }
            if (!foundList || !foundTotal)
                return false;
            _stockGroups = new CanvasGroup[targets.Count];
            for (int i = 0; i < targets.Count; i++)
            {
                // New, unanimated leaf groups only. The RewardsScreen animator's live alpha,
                // transforms, active Container and stock scroll coroutine remain untouched.
                _stockGroups[i] = targets[i].AddComponent<CanvasGroup>();
            }
            _claims = new DeskSaleStockClaims<CanvasGroup>(_stockGroups, scope.ToArray(),
                Suppress, Release, StockHudHandback.HandBack);
            return true;
        }

        // #1523 (H2): a canvas layout change: a themed receipt (a prefab view) is rewritten on the next paint.
        private void OnLayoutChanged()
        {
            if (_themeSlot.IsThemed)
                _paintedReceipt = null;
        }

        // Bind and Unbind only on an ownership edge; a package change re-resolves through
        // OnThemePackagesChanged, never from the per-frame refresh.
        private void SetThemeBound(bool bind)
        {
            if (bind == _themeBound)
                return;
            _themeBound = bind;
            if (bind)
                _themeSlot.Bind(_rect);
            else
                _themeSlot.Unbind();
        }

        internal void OnThemePackagesChanged()
        {
            if (_stopped)
                return;
            if (_themeBound)
                _themeSlot.SyncIfChanged();
            Refresh();
        }

        /// <summary>True while a theme draws the receipt and <paramref name="target"/> is under it (the preset walks skip it).</summary>
        internal bool ThemeOwns(Transform target) =>
            !_stopped && _themeSlot.IsThemed && target.IsChildOf(transform);

        private void LateUpdate() => Refresh();

        internal void Refresh()
        {
            if (_stopped || _group == null)
                return;
            try
            {
                DeskSaleReceiptModel model = DeskSaleHud.Model;
                model.Expire(Time.time);
                HudSurfaceOwner owner = HudSurfaceOwnership.OwnerOf(HudSurface.DeskSale);
                bool owned = owner.Kind == HudSurfaceOwnerKind.Y4ngzUi;
                bool viable = _viable && Hud != null && _stockList != null && _stockTotal != null
                    && Hud.moneyRewardsListText == _stockList && Hud.moneyRewardsTotalText == _stockTotal
                    && Hud.moneyRewardsAnimator == _stockAnimator && _host != null && _host.SourceCanvas != null;
                // #1523 (H2): a lost surface unbinds first, so the theme's chrome is gone before the
                // stock hand-back below.
                SetThemeBound(viable && EventReceiptThemeRules.BindsSlot(owner.Kind, HudThemePackages.RendererFor(HudSurface.DeskSale) != null));
                IHudDeskSaleView view = _themeSlot.Attachment as IHudDeskSaleView;
                if (!ReferenceEquals(view, _view))
                {
                    _view = view;
                    // A new prefab starts from nothing: it gets this receipt's rows and its Show cue; the bare
                    // texts repaint when the prefab goes.
                    _paintedReceipt = null;
                    if (view != null)
                        _cues.Clear();
                }
                bool themed = view != null;
                // Hidden custom HUD remains claimed, otherwise the still-running vanilla rewards
                // animation could leak through a pause/recording/modal hide. Ownership alone changes
                // handback, not the elapsed lifetime or the stock animator's current state.
                bool replaceStock = owned && viable && model.IsActive(Time.time);
                if (!replaceStock)
                {
                    SetAlpha(0f);
                    if (view != null)
                    {
                        GameplayHudHost.SetPrefabLayerAlpha(HudSurface.DeskSale, 0f);
                        (view as IVisorDeskSaleView)?.SetVisible(false);
                    }
                    _claims?.Sync(false, owner.Kind != HudSurfaceOwnerKind.ThirdParty);
                    if (model.Active == null)
                        _cues.Clear();
                    return;
                }
                for (int i = 0; i < _stockGroups.Length; i++)
                {
                    if (_stockGroups[i] == null)
                    {
                        _viable = false;
                        SetAlpha(0f);
                        _claims.Sync(false);
                        return;
                    }
                }
                if (view != null)
                    PaintView(model.Active, view);
                else
                    Paint(model.Active);
                _claims.Sync(true);
                bool suppressed = IsExternallySuppressed(_stockAncestors)
                    || IsExternallySuppressed(_customAncestors);
                bool visible = model.CanPresent(owned, viable, GameplayUiVisibility.IsVisible,
                    suppressed, Time.time) && Hud.moneyRewardsTotalText.gameObject.activeInHierarchy;
                if (view != null)
                {
                    // The prefab's clips, or the visor's own fades, fade the receipt: the layer and the visor's
                    // visibility only gate whether it may show at all.
                    SetAlpha(0f);
                    GameplayHudHost.SetPrefabLayerAlpha(HudSurface.DeskSale, visible ? 1f : 0f);
                    (view as IVisorDeskSaleView)?.SetVisible(visible);
                }
                else
                    SetAlpha(visible ? StockAlpha() : 0f);
                // One Show cue per receipt, on the first frame it is drawn under a theme, and one Hide cue
                // as the lifetime ends.
                if (_cues.Take(model.Active, themed, visible))
                    _themeSlot.PlayCue(HudMotionCue.Show);
                if (view != null && _cues.TakeHide(model.Active, model.IsHideDue(Time.time)))
                    _themeSlot.PlayCue(HudMotionCue.Hide);
                if (view != null)
                {
                    if (visible)
                        view.SetScroll(model.ScrollFraction(Time.time));
                }
                else if (visible && _overflow > 0f)
                {
                    Vector2 position = new Vector2(0f, _overflow * model.ScrollFraction(Time.time));
                    if (_items.rectTransform.anchoredPosition != position)
                        _items.rectTransform.anchoredPosition = position;
                }
            }
            catch (Exception e)
            {
                _viable = false;
                SetAlpha(0f);
                _claims?.Sync(false);
                DeskSaleHud.LogFault(e);
            }
        }

        // #1523 (G3d): a theme's prefab draws the receipt: one write per receipt; the scroll follows per frame.
        private void PaintView(DeskSaleReceipt receipt, IHudDeskSaleView view)
        {
            if (ReferenceEquals(receipt, _paintedReceipt))
                return;
            _paintedReceipt = receipt;
            view.SetHeading(ReceiptTitle);
            view.SetRows(receipt.Rows);
            view.SetTotal(receipt.TotalLabelText, receipt.TotalValueText);
            view.SetScrollHint(receipt.ScrollHintText);
            (view as IVisorDeskSaleView)?.SetReceipt(receipt);
        }

        private void Paint(DeskSaleReceipt receipt)
        {
            float ratio = VanillaHudCanvasHost.ReferenceScaleRatio(_host.SourceCanvas);
            if (!Mathf.Approximately(ratio, _ratio))
            {
                _ratio = ratio;
                _rect.localScale = new Vector3(ratio, ratio, 1f);
                // At 1920x1080: x485..1075; clear of the x1163+ tips/Contracted right rail.
                _rect.anchoredPosition = new Vector2(-180f * ratio, -10f * ratio);
            }
            bool restyle = !_bare;
            if (restyle)
                ApplyBare();
            if (!ReferenceEquals(receipt, _paintedReceipt) || restyle)
            {
                _paintedReceipt = receipt;
                _header.text = ReceiptTitle;
                _items.text = receipt.ItemsText;
                _total.text = receipt.TotalText;
                float contentHeight = Mathf.Max(ListHeight,
                    _items.GetPreferredValues(receipt.ItemsText, Width - 40, float.PositiveInfinity).y);
                _items.rectTransform.sizeDelta = new Vector2(Width - 40, contentHeight);
                _overflow = Mathf.Max(0f, contentHeight - ListHeight);
                _items.rectTransform.anchoredPosition = new Vector2(0f,
                    _overflow * DeskSaleHud.Model.ScrollFraction(Time.time));
                _scrollLabel.text = _overflow > 0f
                    ? receipt.Snapshot.LineCount.ToString(CultureInfo.InvariantCulture) + " item types · scrolling"
                    : string.Empty;
            }
        }

        // #1523 (T2): unthemed, the receipt draws no chrome: its texts white at the authored sizes.
        private void ApplyBare()
        {
            _bare = true;
            _header.color = _items.color = _total.color = _scrollLabel.color = Color.white;
            _header.fontSize = 29f;
            _items.fontSize = 23f;
            _items.lineSpacing = 4f;
            _total.fontSize = 26f;
            _scrollLabel.fontSize = 15f;
        }

        private float StockAlpha()
        {
            float alpha = 1f;
            for (int i = 0; i < _stockAncestors.Length; i++)
            {
                CanvasGroup group = _stockAncestors[i];
                if (group != null)
                {
                    alpha *= group.alpha;
                    if (group.ignoreParentGroups)
                        break;
                }
            }
            return alpha;
        }

        private static bool IsExternallySuppressed(CanvasGroup[] groups)
        {
            for (int i = 0; i < groups.Length; i++)
                if (groups[i] != null && HudSuppressionRegistry.IsSuppressed(groups[i]))
                    return true;
            return false;
        }

        private void SetAlpha(float alpha)
        {
            if (_group != null && !HudSuppressionRegistry.IsSuppressed(_group) && _group.alpha != alpha)
                _group.alpha = alpha;
        }

        private static void Suppress(CanvasGroup group) =>
            HudSuppressionRegistry.Suppress(group, DeskSaleHud.SuppressionHolder);

        private static void Release(CanvasGroup group) =>
            HudSuppressionRegistry.Release(group, DeskSaleHud.SuppressionHolder);

        internal void StandDown()
        {
            ReleaseRenderer();
            Destroy(gameObject);
        }

        private void ReleaseRenderer()
        {
            if (_stopped)
                return;
            _stopped = true;
            _themeBound = false;
            _themeSlot.Unbind();
            SetAlpha(0f);
            _claims?.Sync(false, HudSurfaceOwnership.OwnerOf(HudSurface.DeskSale).Kind != HudSurfaceOwnerKind.ThirdParty);
            GameplayHudHost.LayoutChanged -= OnLayoutChanged;
            for (int i = 0; i < _stockGroups.Length; i++)
            {
                CanvasGroup group = _stockGroups[i];
                if (group != null && !HudSuppressionRegistry.IsSuppressed(group))
                    DestroyImmediate(group); // No deferred removal can kill a successor's new claim.
            }
            enabled = false;
        }

        private void OnDestroy()
        {
            ReleaseRenderer();
            DeskSaleHud.Detached(this);
        }

        private static RectTransform MakeRect(string name, Transform parent, float x, float y, float w, float h)
        {
            var root = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)root.transform;
            rect.SetParent(parent, false);
            Place(rect, x, y, w, h);
            return rect;
        }

        private static void Place(RectTransform rect, float x, float y, float w, float h)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(w, h);
        }

        private static TMP_Text MakeText(string name, Transform parent, TMP_FontAsset font,
            float x, float y, float w, float h)
        {
            var text = MakeRect(name, parent, x, y, w, h).gameObject.AddComponent<TextMeshProUGUI>();
            text.font = font;
            text.raycastTarget = false;
            text.richText = false;
            text.enableWordWrapping = true;
            text.overflowMode = TextOverflowModes.Overflow;
            text.alignment = TextAlignmentOptions.TopLeft;
            text.text = string.Empty;
            return text;
        }
    }
}
