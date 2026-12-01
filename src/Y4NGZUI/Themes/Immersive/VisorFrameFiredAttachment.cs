using System;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The frame fired screen (<see cref="VisorFiredModel"/>) on vanilla's GameOverScreen root. It reads once a frame in its own
    /// ticker whether the stock screen shows and draws while it does; the slots' cues change nothing. Its texts come from the
    /// round-end source the slot binds, read when the source changes. Only the stock MaskImage and Stats are hidden, so the
    /// darkening stays. Its group is free of the gameplay HUD's root gate and takes <see cref="VisorFrameGlassBend.GateAlpha"/>
    /// instead. The round's end does not end it: vanilla resets the ship while the fired screen still shows. While the stock
    /// screen is hidden, a frame costs the light's version check and one read of the stock root's alpha.
    /// </summary>
    internal sealed class VisorFrameFiredAttachment : VisorFrameAttachment
    {
        private static readonly string[] StockPanels = { "MaskImage", "Stats" };

        private readonly VisorFiredModel _model = new VisorFiredModel();
        private readonly VisorQuotaLayoutView _view;
        private readonly RectTransform _root;
        private readonly CanvasGroup[] _ancestors;
        private readonly Action _onChanged;
        private IHudRoundEndSource _source;

        private VisorFrameFiredAttachment(RectTransform root)
            : base("FiredScreen")
        {
            _view = new VisorQuotaLayoutView(this, _model.Layout);
            _root = root;
            _ancestors = root.GetComponentsInParent<CanvasGroup>(true);
            _onChanged = Read;
        }

        /// <summary>
        /// The attachment for vanilla's GameOverScreen root; null for any other root and for a screen without its MaskImage or
        /// Stats, which then stays stock.
        /// </summary>
        internal static VisorFrameFiredAttachment For(Transform root, HUDManager hud)
        {
            if (root == null || hud == null || hud.playersFiredAnimator == null || hud.playersFiredAnimator.transform != root)
                return null;

            var rect = root as RectTransform;
            if (rect == null || root.Find(StockPanels[0]) == null || root.Find(StockPanels[1]) == null)
                return null;

            return new VisorFrameFiredAttachment(rect);
        }

        /// <summary>Takes the fired texts from <paramref name="source"/> (a round-end source; anything else clears them) and follows its changes.</summary>
        public override void BindSource(IHudSurfaceSource source)
        {
            Unsubscribe();
            _source = source as IHudRoundEndSource;
            if (_source != null)
                _source.Changed += _onChanged;
            Read();
            // Bound right after the attach, the texts show at once over the stock view the attach hid.
            if (Built)
            {
                _model.Catch(StockShown(), Time.unscaledTime);
                Show();
            }
        }

        public override void UseLight(VisorHudLight light) => _view.UseLight(light);

        protected override HudSurfaceAttachment ClaimStock(Transform stockRoot) => new VisorStockLeaves(stockRoot, StockPanels);

        protected override void ReleaseOtherStock() => Unsubscribe();

        protected override void Build(RectTransform root)
        {
            VisorFrameGlassBend.FreeOfRootGate(Group);
            _model.SetAdvance(_view.Build(root, Font()));
            root.gameObject.AddComponent<Driver>().Owner = this;
            // Attached or rebuilt while the stock screen shows, the screen shows at once over the stock view it hides.
            _model.Catch(StockShown(), Time.unscaledTime);
            Show();
        }

        private void Tick()
        {
            VisorHudLight.Follow();
            bool shown = StockShown();
            if (!_model.Wakes(shown))
                return;

            // Vanilla's fired sequence may show the stock children again; they are hidden again while the screen shows.
            if (shown)
                Refresh();
            _model.Step(shown, Time.unscaledTime);
            Show();
        }

        // Draws a changed layout and sets the screen's alpha times the gate's; the gate is read only while the screen shows.
        private void Show()
        {
            _view.Draw();
            float alpha = _model.Alpha;
            SetGroupAlpha(alpha > 0f ? alpha * VisorFrameGlassBend.GateAlpha : 0f);
        }

        // The stock screen shows: its root active with a height, and its groups' alpha counted as shown.
        private bool StockShown() =>
            VisorQuotaBannerModel.Shows(VisorQuotaStock.Alpha(_root, _ancestors)) && _root.rect.height > 0f;

        private void Read()
        {
            HudRoundEndState state = _source?.Current;
            _model.SetFired(state?.FiredTitle, state?.FiredBody);
        }

        private void Unsubscribe()
        {
            if (_source != null)
                _source.Changed -= _onChanged;
            _source = null;
        }

        /// <summary>Runs the attachment's frame step from the glass root it lives on.</summary>
        private sealed class Driver : MonoBehaviour
        {
            internal VisorFrameFiredAttachment Owner;

            private void LateUpdate() => Owner?.Tick();
        }
    }
}
