using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>Draws <see cref="HudSurface.Loading"/> on the Immersive frame: vanilla's loading text as two glass lines under the compass line.</summary>
    [ImmersiveSurface(HudSurface.Loading)]
    internal sealed class VisorFrameLoadingRenderer : VisorFrameRenderer
    {
        private readonly List<VisorFrameAttachment> _attachments = new List<VisorFrameAttachment>(1);

        internal override bool HasLiveAttachment => VisorFrameAttachment.AnyLive(_attachments);

        public override HudSurfaceAttachment Attach(Transform root) =>
            VisorFrameAttachment.Open(new VisorFrameLoadingAttachment(), root, _attachments);
    }

    /// <summary>
    /// The frame's loading text (<see cref="IHudLoadingView"/>, fed by <c>LoadingScreenPresenter</c>): vanilla's first line,
    /// read once when the stock view is claimed, and its status, two lines centred under the compass line with no darkening
    /// and no band; <see cref="VisorLoadingTextModel"/> holds the texts, their cut and the fade. The claim hides vanilla's four
    /// loading children, never the root, so vanilla's text, its enabled state and its Animator stay vanilla's. A status the
    /// presenter repeats every tick is one string compare; a new one is cut, measured once and placed. The group ignores the
    /// HUD root's fade and takes the presenter's 1 or 0 from the loading text's gate (<c>LoadingScreenPresenter.Hides</c>)
    /// instead (<see cref="SetLayerAlpha"/>, once a frame), times the fade the Show and Hide cues start. A layer rebuilt
    /// mid-load draws both lines again from the model's texts.
    /// </summary>
    internal sealed class VisorFrameLoadingAttachment : VisorFrameAttachment, IHudLoadingView, IVisorLoadingView
    {
        // Vanilla's first line, a child of the stock view's root.
        private const string LineNode = "LoadText";
        private const float CoverMargin = 8f;

        private readonly VisorLoadingTextModel _model = new VisorLoadingTextModel();
        private readonly VisorTextWidth _measureLine;
        private readonly VisorTextWidth _measureStatus;
        private VisorFrameLabel _line;
        private VisorFrameLabel _status;
        private VisorHudLight _light;
        private Vector4 _cover; // frame px: left, top, right, bottom
        private string _lineText; // vanilla's first line as it read at the claim; null with none
        private string _statusText; // the status the presenter gave last
        private float _lineWidth;
        private float _statusWidth;
        private float _layerAlpha;
        // Seconds of Time.time at the cues; infinity before one, which the fade reads as not shown and not hiding.
        private float _shownAt = float.PositiveInfinity;
        private float _hiddenAt = float.PositiveInfinity;

        internal VisorFrameLoadingAttachment()
            : base("VisorFrameLoading")
        {
            _measureLine = MeasureLine;
            _measureStatus = MeasureStatus;
        }

        public void SetStatus(string text)
        {
            _statusText = text;
            if (Built)
                DrawStatus();
        }

        public void SetHint(string text)
        {
        }

        public void SetMoon(string text)
        {
        }

        public void SetWeather(string text)
        {
        }

        public void SetContract(string text)
        {
        }

        /// <summary>
        /// Show starts the fade in from nothing and ends the boot line, which the loading text replaces, and returns the
        /// fade's length; Hide starts the fade out and returns its length; any other cue does nothing and returns 0.
        /// </summary>
        public override float Play(HudMotionCue cue)
        {
            switch (cue)
            {
                case HudMotionCue.Show:
                    _shownAt = Time.time;
                    _hiddenAt = float.PositiveInfinity;
                    ImmersiveBootHud.End();
                    return VisorFrameNoticeModel.WarningFadeIn;
                case HudMotionCue.Hide:
                    _hiddenAt = Time.time;
                    return VisorFrameNoticeModel.WarningFadeOut;
                default:
                    return 0f;
            }
        }

        /// <summary>The presenter's 1 or 0 from the loading text's gate once a frame: the lines show at that alpha times their fade.</summary>
        public void SetLayerAlpha(float alpha)
        {
            VisorHudLight.Follow();
            _layerAlpha = alpha;
            Fade();
        }

        public override void UseLight(VisorHudLight light)
        {
            _light = light;
            if (!Built)
            {
                // The objects went with the root.
                _line = null;
                _status = null;
                return;
            }

            if (_line == null)
                return;
            _line.UseLight(light);
            _status.UseLight(light);
            CoverLight();
        }

        /// <summary>Reads vanilla's first line, then hides the four loading children through the claim on each of them.</summary>
        protected override HudSurfaceAttachment ClaimStock(Transform stockRoot)
        {
            Transform node = stockRoot.Find(LineNode);
            TMP_Text stock = node != null ? node.GetComponent<TMP_Text>() : null;
            _lineText = stock != null && !string.IsNullOrEmpty(stock.text) ? stock.text : null;
            return new VisorStockLeaves(stockRoot, HudLoadingPrefabRenderer.StockChildren);
        }

        protected override void Build(RectTransform root)
        {
            // The HUD root fades with the Hide HUD settings and takes HUD Opacity; the lines take the loading text's gate instead.
            Group.ignoreParentGroups = true;
            TMP_FontAsset font = Font();
            // The first line is heavy as the pickup line is; VisorPaint.Label makes plain labels only.
            VisorText line = VisorLoadingTextModel.LineStyle;
            _line = new VisorFrameLabel(root, line.Text, font, line.Cap, line.Level, TextAlignmentOptions.Baseline, line.Colour, true);
            _line.SetSpacing(line.Spacing);
            _status = VisorPaint.Label(root, font, VisorLoadingTextModel.StatusStyle);
            _model.Reset();
            _lineWidth = _statusWidth = 0f;
            DrawLine();
            DrawStatus();
            Fade();
        }

        // A text laid out in its label as it draws: the cut asks for the width of each candidate.
        private float MeasureLine(string text, in VisorText style) => Measure(_line, text);

        private float MeasureStatus(string text, in VisorText style) => Measure(_status, text);

        private static float Measure(VisorFrameLabel label, string text)
        {
            label.SetText(text);
            return label.Measure();
        }

        private void Fade()
        {
            float now = Time.time;
            SetGroupAlpha(VisorLoadingTextModel.Level(now - _shownAt, now - _hiddenAt, _layerAlpha));
        }

        private void DrawLine()
        {
            if (!_model.SetLine(_lineText, _measureLine))
                return;
            _line.SetText(_model.Line);
            _lineWidth = _line.Measure();
            Place(_line, _lineWidth, VisorStartupTable.FirstBaseline);
            Cover();
        }

        private void DrawStatus()
        {
            if (!_model.SetStatus(_statusText, _measureStatus))
                return;
            _status.SetText(_model.Status);
            _statusWidth = _status.Measure();
            Place(_status, _statusWidth, VisorLoadingTextModel.SecondBaseline);
            Cover();
        }

        // The text centred on the frame's centre, on the compass line `below` px under it.
        private static void Place(VisorFrameLabel label, float width, float below)
        {
            VisorLoadingTextModel.Fit(VisorFrameLayout.CentreX - width / 2f, VisorFrameLayout.CentreX + width / 2f, below,
                out float x, out float y, out float slope, out float bend);
            label.Place(x, y, slope, 0f, bend);
        }

        // The region both lines may draw in, from the widest line's two ends and middle on the compass line: the light covers it.
        private void Cover()
        {
            float half = Math.Max(_lineWidth, _statusWidth) / 2f;
            if (!(half > 0f))
            {
                _cover = Vector4.zero;
                return;
            }

            float left = VisorFrameLayout.CentreX - half;
            float right = VisorFrameLayout.CentreX + half;
            float high = Math.Min(Math.Min(VisorFrameLayout.CompassBaseY(left), VisorFrameLayout.CompassBaseY(VisorFrameLayout.CentreX)),
                VisorFrameLayout.CompassBaseY(right));
            float low = Math.Max(Math.Max(VisorFrameLayout.CompassBaseY(left), VisorFrameLayout.CompassBaseY(VisorFrameLayout.CentreX)),
                VisorFrameLayout.CompassBaseY(right));
            _cover = new Vector4(left - CoverMargin, high + VisorStartupTable.FirstBaseline - VisorStartupTable.FirstCap - CoverMargin,
                right + CoverMargin, low + VisorLoadingTextModel.SecondBaseline + CoverMargin);
            CoverLight();
        }

        private void CoverLight()
        {
            if (_light != null && Built && _cover.z > _cover.x)
                _light.Cover(this, _cover.x, _cover.y, _cover.z, _cover.w);
        }
    }
}
