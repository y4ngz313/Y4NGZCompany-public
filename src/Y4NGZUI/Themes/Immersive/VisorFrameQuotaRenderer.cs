using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// A frame surface that outlives its stock view's round: the round-end hooks end it at the ship's reset, its leaving and a
    /// disconnect.
    /// </summary>
    internal interface IVisorRoundEndLife
    {
        /// <summary>Puts the surface down at once and forgets what it mirrored; a second call changes nothing.</summary>
        void EndRound();
    }

    /// <summary>
    /// Draws <see cref="HudSurface.Quota"/> on the Immersive frame as ink across the visor's middle: vanilla's quota banners (the
    /// days left, the quota reached, the new quota) on its ProfitQuotaMet root, and the fired screen on its GameOverScreen root,
    /// which the round-end slots bind to the same surface. A hierarchy that differs gets no attachment and stays stock.
    /// </summary>
    [ImmersiveSurface(HudSurface.Quota)]
    internal sealed class VisorFrameQuotaRenderer : VisorFrameRenderer
    {
        private readonly List<VisorFrameAttachment> _attachments = new List<VisorFrameAttachment>(2);

        internal override bool HasLiveAttachment => VisorFrameAttachment.AnyLive(_attachments);

        public override HudSurfaceAttachment Attach(Transform root)
        {
            HUDManager hud = HUDManager.Instance;
            VisorFrameAttachment attachment = (VisorFrameAttachment)VisorFrameFiredAttachment.For(root, hud)
                ?? VisorFrameQuotaAttachment.For(root, hud);
            return attachment != null ? VisorFrameAttachment.Open(attachment, root, _attachments) : null;
        }
    }

    /// <summary>
    /// Draws a <see cref="VisorQuotaLayout"/> under a quota view's glass root: a label per text slot, made the first time a layout
    /// puts text there with that slot's cap and level; the rules as glow and ink strokes; the warning triangle. It writes only
    /// when the layout's version moved, the strokes only when its rules did, and gives the light the layout's cover.
    /// </summary>
    internal sealed class VisorQuotaLayoutView
    {
        private readonly IVisorHudLightMember _member;
        private readonly VisorQuotaLayout _layout;
        private readonly VisorFrameStrokes _strokes = new VisorFrameStrokes();
        private readonly List<VisorFrameLabel> _labels = new List<VisorFrameLabel>(8);
        private VisorMeshGroup _triangleGroup; // copied on the first build that finds the part and kept for the view's life
        private Transform _root;
        private TMP_FontAsset _font;
        private VisorFrameMeshPair _triangle;
        private VisorFrameInk _glow;
        private VisorFrameInk _ink;
        private VisorHudLight _light;
        private int _drawnVersion = -1;
        private int _drawnRules = -1;

        internal VisorQuotaLayoutView(IVisorHudLightMember member, VisorQuotaLayout layout)
        {
            _member = member;
            _layout = layout;
        }

        /// <summary>
        /// Builds the view under <paramref name="root"/>, its labels under their own canvas, and returns the font's measured advance
        /// per cap height; the labels come with the first layouts that use them.
        /// </summary>
        internal float Build(RectTransform root, TMP_FontAsset font)
        {
            _root = root;
            _font = font;
            _labels.Clear();
            root.gameObject.AddComponent<Canvas>();
            float advance = VisorFontRuler.AdvancePerCap(root, font, VisorQuotaBannerTable.WordsCap, ImmersiveStyle.DefaultAdvancePerCap);
            _glow = VisorFrameInk.Create(root, "RulesGlow", _strokes, true);
            if (_triangleGroup == null)
            {
                VisorMeshPart part = ImmersiveThemePackage.Part(ImmersiveThemePackage.WarningTriangle);
                if (part != null)
                    _triangleGroup = new VisorMeshGroup(part);
            }

            _triangle = _triangleGroup != null ? VisorFrameMeshPair.Create(root, "Triangle", _triangleGroup) : null;
            _ink = VisorFrameInk.Create(root, "RulesInk", _strokes, false);
            RaiseInk();
            _drawnVersion = -1;
            _drawnRules = -1;
            return advance;
        }

        internal void UseLight(VisorHudLight light)
        {
            _light = light;
            if (_root == null)
                return;

            for (int i = 0; i < _labels.Count; i++)
                _labels[i]?.UseLight(light);
            _ink.material = light != null ? light.GraphicMaterial : null;
            _triangle?.UseLight(light);
            Cover();
        }

        /// <summary>Writes a changed layout: each label's text, spacing, colour and place, the rules, the triangle and the light's rectangle.</summary>
        internal void Draw()
        {
            if (_root == null || _layout.Version == _drawnVersion)
                return;

            _drawnVersion = _layout.Version;
            int count = _layout.TextCount;
            for (int i = 0; i < count; i++)
            {
                VisorQuotaText text = _layout.Text(i);
                if (text.Text.Length == 0)
                {
                    if (i < _labels.Count)
                        _labels[i]?.Show(false);
                    continue;
                }

                VisorFrameLabel label = Label(i, text);
                label.SetText(text.Text);
                label.SetSpacing(text.Spacing);
                label.SetColour(Colour(text.Ink));
                VisorFrameGlassBend.Place(label, text.X, text.Y);
                label.Show(true);
            }

            for (int i = count; i < _labels.Count; i++)
                _labels[i]?.Show(false);

            if (_layout.RulesVersion != _drawnRules)
            {
                _drawnRules = _layout.RulesVersion;
                _strokes.Clear();
                for (int i = 0; i < _layout.RuleCount; i++)
                {
                    VisorQuotaRule rule = _layout.Rule(i);
                    VisorFrameGlassBend.Rule(_strokes, rule.X0, rule.X1, rule.Y, VisorQuotaBannerTable.RuleLevel, VisorQuotaBannerTable.RuleWidth,
                        Colour(rule.Ink));
                }

                _glow.SetVerticesDirty();
                _ink.SetVerticesDirty();
            }

            if (_triangle != null)
            {
                bool shown = _layout.Triangle;
                if (_triangle.Under.enabled != shown)
                {
                    _triangle.Under.enabled = shown;
                    _triangle.Light.enabled = shown;
                }

                if (shown)
                    _triangle.Place(_layout.TriangleX, _layout.TriangleY, _layout.TriangleSlope, VisorQuotaBannerTable.TriangleScale);
            }

            Cover();
        }

        // The label of slot index, made the first time a layout puts text there; the ink stays drawn over it.
        private VisorFrameLabel Label(int index, VisorQuotaText text)
        {
            while (_labels.Count <= index)
                _labels.Add(null);
            VisorFrameLabel label = _labels[index];
            if (label != null)
                return label;

            label = new VisorFrameLabel(_root, "Text" + index, _font, text.Cap, text.Level, TextAlignmentOptions.Baseline, ImmersiveStyle.Frame);
            label.UseLight(_light);
            _labels[index] = label;
            RaiseInk();
            return label;
        }

        // The glow, the triangle's edge and halo, and the labels draw first; the triangle's ink and the rules' ink over them.
        private void RaiseInk()
        {
            _triangle?.Light.transform.SetAsLastSibling();
            _ink.transform.SetAsLastSibling();
        }

        private void Cover()
        {
            if (_light == null)
                return;
            VisorQuotaBox cover = _layout.Cover;
            _light.Cover(_member, cover.Left, cover.Top, cover.Right, cover.Bottom);
        }

        private static Color32 Colour(VisorQuotaInk ink) => ink == VisorQuotaInk.Warning ? ImmersiveStyle.Warning : ImmersiveStyle.Frame;
    }

    /// <summary>What a quota view reads of its stock view.</summary>
    internal static class VisorQuotaStock
    {
        /// <summary>
        /// The stock root's alpha: 0 while it is inactive, else the product of its enabled groups' alphas (<paramref name="ancestors"/>,
        /// its own and its parents', nearest first) up to the first that ignores its parents.
        /// </summary>
        internal static float Alpha(Transform root, CanvasGroup[] ancestors)
        {
            if (root == null || !root.gameObject.activeInHierarchy)
                return 0f;

            float alpha = 1f;
            for (int i = 0; i < ancestors.Length; i++)
            {
                CanvasGroup group = ancestors[i];
                if (group == null || !group.enabled)
                    continue;
                alpha *= group.alpha;
                if (group.ignoreParentGroups)
                    break;
            }

            return alpha;
        }

        /// <summary>True while <paramref name="rect"/> is active with a height.</summary>
        internal static bool Visible(RectTransform rect) => rect.gameObject.activeInHierarchy && rect.rect.height > 0f;
    }

    /// <summary>
    /// The frame quota banner (<see cref="VisorQuotaBannerModel"/>). It mirrors vanilla's still-running banner once a frame in its
    /// own ticker, through its own <see cref="IHudQuotaBannersView"/> setters, and draws the banner the stock page shows; the
    /// slots' cues change nothing. Only the stock root's DaysLeft, MetQuota and NewQuota children are hidden, so the root's
    /// visibility stays readable. Its group is free of the gameplay HUD's root gate and takes
    /// <see cref="VisorFrameGlassBend.GateAlpha"/> instead. While no banner shows, a frame costs the light's version check and one
    /// read of the stock root's alpha.
    /// </summary>
    internal sealed class VisorFrameQuotaAttachment : VisorFrameAttachment, IHudQuotaBannersView, IVisorRoundEndLife
    {
        private const string DaysPanel = "DaysLeft", MetPanel = "MetQuota", QuotaPanel = "NewQuota";
        private static readonly string[] StockPanels = { DaysPanel, MetPanel, QuotaPanel };

        private readonly VisorQuotaBannerModel _model = new VisorQuotaBannerModel();
        private readonly VisorQuotaLayoutView _view;
        private readonly Transform _root;
        private readonly TMP_Text _days;
        private readonly TMP_Text _quota;
        private readonly TMP_Text _label;
        private readonly TMP_Text _bonus;
        private readonly RectTransform _daysMask;
        private readonly RectTransform _quotaMask;
        private readonly RectTransform _met;
        private readonly CanvasGroup[] _ancestors;
        private string _daysText; // vanilla's days text as last mirrored

        private VisorFrameQuotaAttachment(Transform root, HUDManager hud, TMP_Text label, RectTransform daysMask,
            RectTransform quotaMask, RectTransform met)
            : base("QuotaBanners")
        {
            _view = new VisorQuotaLayoutView(this, _model.Layout);
            _root = root;
            _days = hud.profitQuotaDaysLeftText;
            _quota = hud.newProfitQuotaText;
            _label = label;
            _bonus = hud.reachedProfitQuotaBonusText;
            _daysMask = daysMask;
            _quotaMask = quotaMask;
            _met = met;
            _ancestors = root.GetComponentsInParent<CanvasGroup>(true);
            // Attached while a banner is up, it takes vanilla's current urgency; DisplayDaysLeft sets it through SetUrgent
            // before its Show cue.
            Animator animator = hud.reachedProfitQuotaAnimator;
            _model.SetUrgent(animator.isActiveAndEnabled && animator.GetCurrentAnimatorStateInfo(0).IsName("NewQuotaDaysLeft"));
        }

        /// <summary>
        /// The attachment for vanilla's ProfitQuotaMet root, with the stock parts it reads; null for any other root (the fired
        /// screen's) and for a hierarchy that differs, which then stays stock.
        /// </summary>
        internal static VisorFrameQuotaAttachment For(Transform root, HUDManager hud)
        {
            if (root == null || hud == null || hud.reachedProfitQuotaAnimator == null || hud.reachedProfitQuotaAnimator.transform != root
                || hud.profitQuotaDaysLeftText == null || hud.newProfitQuotaText == null || hud.reachedProfitQuotaBonusText == null)
                return null;

            Transform daysPanel = root.Find(DaysPanel);
            Transform quotaPanel = root.Find(QuotaPanel);
            Transform metPanel = root.Find(MetPanel);
            Transform daysBacking = hud.profitQuotaDaysLeftText.transform.parent;
            var daysMask = daysBacking != null ? daysBacking.parent as RectTransform : null;
            var quotaMask = hud.newProfitQuotaText.transform.parent as RectTransform;
            var met = metPanel != null ? metPanel.Find("Image") as RectTransform : null;
            Transform labelNode = quotaMask != null ? quotaMask.Find("MetQuotaText") : null;
            TMP_Text label = labelNode != null ? labelNode.GetComponent<TMP_Text>() : null;
            if (daysPanel == null || quotaPanel == null || met == null || label == null
                || daysMask == null || !daysMask.IsChildOf(daysPanel)
                || quotaMask == null || !quotaMask.IsChildOf(quotaPanel)
                || !hud.reachedProfitQuotaBonusText.transform.IsChildOf(metPanel))
                return null;

            return new VisorFrameQuotaAttachment(root, hud, label, daysMask, quotaMask, met);
        }

        /// <summary>The slots' refresh after vanilla rewrote the banner texts: hides the stock children again and mirrors the texts.</summary>
        public override void Refresh()
        {
            base.Refresh();
            if (StockLive)
                Mirror(VisorQuotaStock.Visible(_quotaMask), BonusShows());
        }

        public void SetDaysLeft(string value, string label) => _model.SetDaysLeft(value, label);
        public void SetUrgent(bool urgent) => _model.SetUrgent(urgent);
        public void SetNewQuota(string label, string value) => _model.SetNewQuota(label, value);
        public void SetOvertime(string text) => _model.SetOvertime(text);
        public void SetMet(bool shown) => _model.SetMet(shown);

        public void EndRound()
        {
            _model.End();
            _daysText = null;
            _view.Draw();
            ShowGroup();
        }

        public override void UseLight(VisorHudLight light) => _view.UseLight(light);

        protected override HudSurfaceAttachment ClaimStock(Transform stockRoot) => new VisorStockLeaves(stockRoot, StockPanels);

        protected override void Build(RectTransform root)
        {
            VisorFrameGlassBend.FreeOfRootGate(Group);
            _model.SetAdvance(_view.Build(root, Font()));
            root.gameObject.AddComponent<Driver>().Owner = this;
            // Attached or rebuilt while the stock banner shows, the banner shows at once over the stock view it hides.
            float stock = VisorQuotaStock.Alpha(_root, _ancestors);
            ReadStock(stock, out bool days, out bool quota);
            _model.Catch(stock, days, quota, Time.unscaledTime);
            _view.Draw();
            ShowGroup();
        }

        private void Tick()
        {
            VisorHudLight.Follow();
            float stock = VisorQuotaStock.Alpha(_root, _ancestors);
            if (!_model.Wakes(stock))
                return;

            ReadStock(stock, out bool days, out bool quota);
            _model.Step(stock, days, quota, Time.unscaledTime);
            _view.Draw();
            ShowGroup();
        }

        // Which stock pages show; while any does, hides the stock children again and mirrors vanilla's texts through the view's
        // setters. Nothing is read or written while the stock root does not show.
        private void ReadStock(float stock, out bool days, out bool quota)
        {
            days = false;
            quota = false;
            if (!VisorQuotaBannerModel.Shows(stock) || !StockLive)
                return;

            days = VisorQuotaStock.Visible(_daysMask);
            quota = VisorQuotaStock.Visible(_quotaMask);
            bool bonus = BonusShows();
            bool met = VisorQuotaStock.Visible(_met) || bonus;
            SetMet(met);
            if (!days && !quota && !met)
                return;

            base.Refresh();
            Mirror(quota, bonus);
        }

        private void Mirror(bool quota, bool bonus)
        {
            string days = _days.text ?? string.Empty;
            if (!string.Equals(days, _daysText, StringComparison.Ordinal))
            {
                _daysText = days;
                // Vanilla writes the count and its caption into one text; it is split only when it changed.
                VisorQuotaBannerModel.SplitDays(days, out string count, out string caption);
                SetDaysLeft(count, caption);
            }

            if (quota)
                SetNewQuota(_label.text, _quota.text);
            SetOvertime(bonus ? _bonus.text : string.Empty);
        }

        // The banner's alpha times the gate's; the gate is read only while the banner shows.
        private void ShowGroup()
        {
            float alpha = _model.Alpha;
            SetGroupAlpha(alpha > 0f ? alpha * VisorFrameGlassBend.GateAlpha : 0f);
        }

        private bool StockLive =>
            _root != null && _days != null && _quota != null && _label != null && _bonus != null
            && _daysMask != null && _quotaMask != null && _met != null;

        private bool BonusShows() => _bonus.isActiveAndEnabled && !string.IsNullOrEmpty(_bonus.text);

        /// <summary>Runs the attachment's frame step from the glass root it lives on.</summary>
        private sealed class Driver : MonoBehaviour
        {
            internal VisorFrameQuotaAttachment Owner;

            private void LateUpdate() => Owner?.Tick();
        }
    }
}
