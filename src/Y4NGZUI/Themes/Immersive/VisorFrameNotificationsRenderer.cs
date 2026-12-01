using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// Draws <see cref="HudSurface.Notifications"/> on the Immersive frame: one text line low in the visor, with the warning
    /// triangle before it for a warning or a danger.
    /// </summary>
    [ImmersiveSurface(HudSurface.Notifications)]
    internal sealed class VisorFrameNotificationsRenderer : VisorFrameRenderer
    {
        private readonly List<VisorFrameAttachment> _attachments = new List<VisorFrameAttachment>(1);

        internal override bool HasLiveAttachment => VisorFrameAttachment.AnyLive(_attachments);

        /// <summary>
        /// True while a live line of this surface shows a notice. Read where it is needed, never kept: a line that was
        /// disposed or lost its glass layer no longer counts, so no reader can be left with a stale answer.
        /// </summary>
        internal bool NoticeShowing
        {
            get
            {
                for (int i = 0; i < _attachments.Count; i++)
                {
                    if (((VisorFrameNotificationsAttachment)_attachments[i]).Showing)
                        return true;
                }

                return false;
            }
        }

        public override HudSurfaceAttachment Attach(Transform root) =>
            VisorFrameAttachment.Open(new VisorFrameNotificationsAttachment(), root, _attachments);
    }

    /// <summary>
    /// The warning line. It is the notification view (<see cref="IHudNotificationView"/>, fed by <c>NotificationRenderer</c> as
    /// Hairline's prefab is, which also retires the legacy cards and the status lane) and takes the queue's entries
    /// (<see cref="IVisorNotificationEntries"/>): the replay copies each of the nine slots into a <see cref="VisorNoticeLine"/>,
    /// which picks the one message to show (<see cref="VisorNoticeRules"/> holds the look, text and clock rules; it asks this
    /// label for the text's width, so the line is cut to fit). While built, one <c>Canvas.willRenderCanvases</c> handler
    /// settles the pick, redraws the text and the triangle only when the
    /// shown message, its text or its look changed, and fades the whole group by its alpha; with nothing queued it returns at
    /// once. The label's colour and level are written only when the look changes, never per frame.
    /// </summary>
    internal sealed class VisorFrameNotificationsAttachment : VisorFrameAttachment, IHudNotificationView, IVisorNotificationEntries, IVisorInkUser
    {
        private const float RegionMargin = 8f;

        private readonly VisorNoticeLine _line;
        // The part as a group, copied on the first build that finds it and kept for the attachment's life.
        private VisorMeshGroup _part;
        private VisorFrameMeshPair _triangle;
        private VisorFrameLabel _label;
        private VisorHudLight _light;
        private VisorInk _visorInk;
        private Vector4 _cover; // frame px: left, top, right, bottom
        private float _textWidth;
        private string _drawnText;
        private bool _probed;
        private int _drawnVersion = -1;
        private bool _inkWarning;
        private bool _subscribed;

        internal VisorFrameNotificationsAttachment()
            : base("VisorFrameNotifications")
        {
            _line = new VisorNoticeLine(Measure);
        }

        /// <summary>True while this line is on the glass and shows a message, a fade-out included.</summary>
        internal bool Showing => Live && _line.Active;

        public void SetEntry(HudNotificationLane lane, int index, NotificationEntry entry) =>
            _line.Set((NotificationLane)lane, index, entry);

        /// <summary>The line reads the entries instead: the replay's text carries the overflow count and a label prefix.</summary>
        public void SetCard(HudNotificationLane lane, int index, string header, string body, bool warning, bool active)
        {
        }

        /// <summary>The fade-in's length; nothing plays on the glass for the cue.</summary>
        public float PlayShow(HudNotificationLane lane, int index) => VisorFrameNoticeModel.WarningFadeIn;

        /// <summary>The fade-out's length, so the replay's hide cue lands where the line starts to fade.</summary>
        public float PlayHide(HudNotificationLane lane, int index) => VisorFrameNoticeModel.WarningFadeOut;

        public float PlayWarning(HudNotificationLane lane, int index) => 0f;

        // The frame line is not under the stock player-info element, so that element's alpha, which this lane alpha follows,
        // must not dim a status line: it reaches the glass at a tip's level. Unproven in game.
        public void SetLaneAlpha(HudNotificationLane lane, float alpha)
        {
        }

        public override void UseLight(VisorHudLight light)
        {
            _light = light;
            if (!Built)
            {
                // The objects went with the root.
                _label = null;
                _triangle = null;
                _drawnVersion = -1;
                Unsubscribe();
                return;
            }

            if (_label == null)
                return;
            _label.UseLight(light);
            _triangle?.UseLight(light);
            CoverLight();
        }

        protected override void Build(RectTransform root)
        {
            _label = new VisorFrameLabel(root, "Text", Font(), VisorFrameNoticeModel.WarningCap, VisorNoticeRules.InfoLevel,
                TextAlignmentOptions.Baseline, ImmersiveStyle.Frame, true);
            _label.SetSpacing(VisorFrameNoticeModel.WarningSpacing);
            _inkWarning = false;
            _drawnText = null;
            if (_part == null)
            {
                VisorMeshPart part = ImmersiveThemePackage.Part(ImmersiveThemePackage.WarningTriangle);
                if (part != null)
                    _part = new VisorMeshGroup(part);
            }

            if (_part != null)
            {
                _triangle = VisorFrameMeshPair.Create(root, "Triangle", _part);
                // Its edge and halo, then its ink, as the vitals' pairs stack.
                _triangle.Light.transform.SetAsLastSibling();
            }

            if (!_subscribed)
            {
                _subscribed = true;
                Canvas.willRenderCanvases += Tick;
            }

            Redraw();
        }

        protected override void ReleaseOtherStock() => Unsubscribe();

        // The width the line's text rule asks for: a text laid out in the label as it draws. The label then holds a probe, so
        // the next redraw writes the shown text again.
        private float Measure(string text)
        {
            _probed = true;
            _drawnText = null;
            _label.SetText(text);
            return _label.Measure();
        }

        private void Tick()
        {
            if (!Built || (_line.Idle && _drawnVersion == _line.Version))
                return;

            float now = Time.time;
            _line.Step(now);
            if (_drawnVersion != _line.Version || _probed)
                Redraw();
            SetGroupAlpha(_line.Alpha(now));
        }

        // The shown message's text, look and places; none shows nothing. The text is made and measured only when it changed.
        private void Redraw()
        {
            _drawnVersion = _line.Version;
            _probed = false;
            ReportInk();
            if (!_line.Active)
            {
                SetGroupAlpha(0f);
                return;
            }

            bool warning = VisorNoticeRules.TriangleFor(_line.Tier);
            if (warning != _inkWarning)
            {
                _inkWarning = warning;
                _label.SetColour(warning ? ImmersiveStyle.Warning : ImmersiveStyle.Frame);
                _label.SetLevel(VisorNoticeRules.LevelFor(_line.Tier));
            }

            if (!string.Equals(_drawnText, _line.Text, StringComparison.Ordinal))
            {
                _drawnText = _line.Text;
                _label.SetText(_drawnText);
                _textWidth = _label.Measure();
            }

            bool triangle = warning && _triangle != null;
            float left = VisorFrameNoticeModel.WarningTextLeft(_textWidth, triangle);
            VisorLineFit fit = VisorLineFit.Of(left, _textWidth, VisorFrameNoticeModel.WarningAboveChin);
            _label.Place(fit.X, fit.Y, fit.Slope, 0f, fit.Bend);
            float originX = VisorFrameNoticeModel.WarningOrigin(_textWidth);
            if (_triangle != null)
            {
                _triangle.Under.enabled = _triangle.Light.enabled = triangle;
                if (triangle)
                    _triangle.Place(originX, VisorFrameNoticeModel.WarningTriangleY(originX), VisorFrameNoticeModel.WarningTriangleSlope(originX));
            }

            float top = fit.Highest - (triangle ? VisorInkSlots.TriangleHeight + VisorFrameNoticeModel.WarningTriangleLift : VisorFrameNoticeModel.WarningCap);
            _cover = new Vector4((triangle ? originX - VisorInkSlots.TriangleReach : left) - RegionMargin, top - RegionMargin,
                left + _textWidth + RegionMargin, fit.Lowest + RegionMargin);
            CoverLight();
        }

        // The region the line may draw in, once it has drawn: the light covers it for the stencil.
        private void CoverLight()
        {
            if (_light != null && Built && _cover.z > _cover.x)
                _light.Cover(this, _cover.x, _cover.y, _cover.z, _cover.w);
        }

        // The line's whole slot (VisorInkSlots.Notice, whatever the text and the tier) while it shows a message, a fade-out
        // included; nothing otherwise.
        private void ReportInk() => VisorInkSlots.Notice(_visorInk, this, Built && _label != null && _line.Active);

        public void UseInk(VisorInk ink)
        {
            if (!ReferenceEquals(ink, _visorInk))
                _visorInk?.Clear(this);
            _visorInk = ink;
            ReportInk();
        }

        private void Unsubscribe()
        {
            if (!_subscribed)
                return;
            _subscribed = false;
            Canvas.willRenderCanvases -= Tick;
        }
    }
}
