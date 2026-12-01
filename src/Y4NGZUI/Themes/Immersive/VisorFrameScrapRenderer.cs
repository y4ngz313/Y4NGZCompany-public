using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// Draws <see cref="HudSurface.ScrapCollected"/> on the Immersive frame: one text line low in the visor, the item's value
    /// and its name (<c>+42 LARGE AXLE</c>), or the scan's total held on it while no pickup shows.
    /// </summary>
    [ImmersiveSurface(HudSurface.ScrapCollected)]
    internal sealed class VisorFrameScrapRenderer : VisorFrameRenderer
    {
        private readonly List<VisorFrameAttachment> _attachments = new List<VisorFrameAttachment>(1);
        private string _heldValue; // null while no total is held
        private string _heldWords;

        internal override bool HasLiveAttachment => VisorFrameAttachment.AnyLive(_attachments);

        public override HudSurfaceAttachment Attach(Transform root)
        {
            var attachment = new VisorFrameScrapAttachment(root);
            if (_heldValue != null)
                attachment.Hold(_heldValue, _heldWords);
            return VisorFrameAttachment.Open(attachment, root, _attachments);
        }

        /// <summary>
        /// Holds the scan's total (<see cref="VisorPickupLine.Hold"/>) on every pickup line, one attached later included,
        /// until <see cref="ReleaseTotal"/>; the texts already held change nothing.
        /// </summary>
        internal void HoldTotal(string value, string words)
        {
            value = value ?? string.Empty;
            words = words ?? string.Empty;
            if (string.Equals(value, _heldValue, StringComparison.Ordinal) && string.Equals(words, _heldWords, StringComparison.Ordinal))
                return;

            _heldValue = value;
            _heldWords = words;
            for (int i = 0; i < _attachments.Count; i++)
                ((VisorFrameScrapAttachment)_attachments[i]).Hold(value, words);
        }

        /// <summary>
        /// Lets the held total go from every pickup line: fading out (<paramref name="fade"/>, the game no longer shows it)
        /// or at once (the scan handed back); nothing while none is held.
        /// </summary>
        internal void ReleaseTotal(bool fade)
        {
            if (_heldValue == null)
                return;

            _heldValue = _heldWords = null;
            for (int i = 0; i < _attachments.Count; i++)
                ((VisorFrameScrapAttachment)_attachments[i]).Release(fade);
        }
    }

    /// <summary>
    /// The pickup line. The consumer's mirrored cards (the stock claim hides them) stay the source: at each Show cue the
    /// attachment reads the cue card's header and value texts, and the line (<see cref="VisorPickupLine"/>, a new popup
    /// replacing the last) rises to its place, holds and fades (<see cref="VisorFrameNoticeModel"/>); a held entry (the
    /// scan's total) shows while no popup does and no notice shows on the warning line (read from that surface at each
    /// cue, hold and tick). A card already up when the surface attached shows nothing. While built,
    /// one <c>Canvas.willRenderCanvases</c> handler writes the alpha, moves the two labels during the rise and takes the
    /// held entry's texts when it shows again, and returns at once when no line shows; the line outlives a rebuilt glass
    /// layer and <see cref="Build"/> draws it again. The stock hologram (the item model under each stock card's item
    /// container) is hidden with <c>Renderer.forceRenderingOff</c> at each cue, and given back in the dispose.
    /// </summary>
    internal sealed class VisorFrameScrapAttachment : VisorFrameAttachment, IVisorInkUser
    {
        private const float RegionMargin = 8f;

        private readonly Transform _stockRoot;
        private readonly VisorForcedOff<Renderer> _hologram = new VisorForcedOff<Renderer>(
            part => part != null,
            part => part.forceRenderingOff,
            (part, hidden) => part.forceRenderingOff = hidden);
        private readonly List<Renderer> _scratch = new List<Renderer>(16);
        private readonly VisorPickupLine _line = new VisorPickupLine();
        private VisorFrameLabel _value;
        private VisorFrameLabel _name;
        private VisorHudLight _light;
        private VisorInk _visorInk;
        private VisorLineFit _valueFit;
        private VisorLineFit _nameFit;
        private float _valueLeft; // frame px
        private float _valueWidth;
        private float _nameLeft;
        private float _nameWidth;
        private float _drawnRise = float.NaN;
        private bool _subscribed;

        internal VisorFrameScrapAttachment(Transform stockRoot)
            : base("VisorFrameScrap")
        {
            _stockRoot = stockRoot;
        }

        /// <summary>One cue per new popup: the line takes the cue card's texts and starts again.</summary>
        public override float Play(HudMotionCue cue)
        {
            IScrapCollectedThemeHost host = ScrapCollectedHud.FindThemeHost(_stockRoot);
            if (cue != HudMotionCue.Show || host == null || (uint)host.CueCard >= (uint)host.CardCount)
                return 0f;

            int card = host.CueCard;
            TextMeshProUGUI value = host.GetCardValue(card);
            TextMeshProUGUI name = host.GetCardHeader(card);
            SyncNotice(Time.time);
            _line.Show(value != null ? value.text : null, name != null ? name.text : null, Time.time);
            HideHologram(card);
            if (Built)
                DrawLine();
            return 0f;
        }

        /// <summary>Holds the scan's total on the line and draws it.</summary>
        internal void Hold(string value, string words)
        {
            SyncNotice(Time.time);
            _line.Hold(value, words, Time.time);
            if (Built)
                DrawLine();
        }

        /// <summary>The held total fades out (the tick draws the fade) or goes at once; a pickup up keeps showing.</summary>
        internal void Release(bool fade)
        {
            if (fade)
            {
                _line.Release(Time.time);
                return;
            }

            _line.ReleaseNow();
            ReportInk();
            if (!_line.Active)
                SetGroupAlpha(0f);
        }

        public override void UseLight(VisorHudLight light)
        {
            _light = light;
            if (!Built)
            {
                // The objects went with the root.
                _value = _name = null;
                Unsubscribe();
                return;
            }

            if (_value == null)
                return;
            _value.UseLight(light);
            _name.UseLight(light);
            CoverLight();
        }

        protected override void Build(RectTransform root)
        {
            TMP_FontAsset font = Font();
            _value = new VisorFrameLabel(root, "Value", font, VisorFrameNoticeModel.PickupValueCap,
                VisorFrameNoticeModel.PickupValueLevel, TextAlignmentOptions.Baseline, ImmersiveStyle.Frame, true);
            _name = new VisorFrameLabel(root, "Name", font, VisorFrameNoticeModel.PickupNameCap,
                VisorFrameNoticeModel.PickupNameLevel, TextAlignmentOptions.Baseline, ImmersiveStyle.Frame, true);
            _name.SetSpacing(VisorFrameNoticeModel.PickupNameSpacing);
            if (!_subscribed)
            {
                _subscribed = true;
                Canvas.willRenderCanvases += Tick;
            }

            HideCardsAlreadyUp();
            DrawLine();
        }

        protected override void ReleaseOtherStock()
        {
            Unsubscribe();
            _hologram.Restore();
        }

        // A popup already up when the line attaches has no cue to come: its stock box is hidden by the claim, so its item model goes with it.
        private void HideCardsAlreadyUp()
        {
            IScrapCollectedThemeHost host = ScrapCollectedHud.FindThemeHost(_stockRoot);
            if (host == null)
                return;
            for (int i = 0; i < host.CardCount; i++)
            {
                RectTransform card = host.GetCardRect(i);
                if (card != null && card.gameObject.activeInHierarchy)
                    HideHologram(i);
            }
        }

        // The line's texts, widths and places, then its first draw: for a cue or a hold just taken or a layer just built.
        private void DrawLine()
        {
            ReportInk();
            if (!_line.Active)
            {
                SetGroupAlpha(0f);
                return;
            }

            TakeTexts();
            Fit();
            Draw(Time.time);
        }

        // The line's texts into the labels, and the widths of those that changed; true when one changed.
        private bool TakeTexts()
        {
            bool value = _value.SetText(_line.Value);
            if (value)
                _valueWidth = _value.Measure();
            bool name = _name.SetText(_line.Name);
            if (name)
                _nameWidth = _name.Measure();
            return value || name;
        }

        // The labels' places from their widths, and the light's cover.
        private void Fit()
        {
            VisorFrameNoticeModel.PickupPlace(_valueWidth, _nameWidth, out _valueLeft, out _nameLeft);
            _valueFit = VisorLineFit.Of(_valueLeft, _valueWidth, VisorFrameNoticeModel.PickupAboveChin);
            _nameFit = VisorLineFit.Of(_nameLeft, _nameWidth, VisorFrameNoticeModel.PickupAboveChin);
            _drawnRise = float.NaN;
            CoverLight();
        }

        private void Tick()
        {
            if (!Built || !_line.Active)
                return;

            float now = Time.time;
            SyncNotice(now);
            if (_line.Done(now))
            {
                _line.Clear();
                ReportInk();
                SetGroupAlpha(0f);
                return;
            }

            // The held entry shows again once a popup has gone, with texts no call brought.
            if (TakeTexts())
                Fit();
            Draw(now);
        }

        // The alpha, and the labels' baseline while the line is still rising to its rest.
        private void Draw(float now)
        {
            SetGroupAlpha(_line.Alpha(now));
            float rise = _line.Rise(now);
            if (rise == _drawnRise)
                return;
            _drawnRise = rise;
            _value.Place(_valueFit.X, _valueFit.Y + rise, _valueFit.Slope, 0f, _valueFit.Bend);
            _name.Place(_nameFit.X, _nameFit.Y + rise, _nameFit.Slope, 0f, _nameFit.Bend);
        }

        // Whether the warning line shows a notice, asked of that surface each time it matters: no state is kept here that a
        // surface or a theme change could leave behind, so a total never stays hidden for a notice that is gone.
        private void SyncNotice(float now)
        {
            var notices = ImmersiveSurfaces.Live.For(HudSurface.Notifications) as VisorFrameNotificationsRenderer;
            _line.NoticeShowing(notices != null && notices.NoticeShowing, now);
            ReportInk();
        }

        private void CoverLight()
        {
            if (_light == null || !Built || !_line.Active)
                return;
            float top = Math.Min(_valueFit.Highest, _nameFit.Highest) - VisorFrameNoticeModel.PickupValueCap - RegionMargin;
            float bottom = Math.Max(_valueFit.Lowest, _nameFit.Lowest) + VisorFrameNoticeModel.PickupRiseStart + RegionMargin;
            _light.Cover(this, _valueLeft - RegionMargin, top, _nameLeft + _nameWidth + RegionMargin, bottom);
        }

        // The line's whole slot (VisorInkSlots.Pickup, whatever the texts' widths while they count up) while a pickup or the
        // held total is drawn; nothing otherwise, a held total hidden by a notice included.
        private void ReportInk() => VisorInkSlots.Pickup(_visorInk, this, Built && _value != null && _line.Shows);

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

        // The stock card's item container holds the hologram (as ScrapCollectedChromeTarget names it): every renderer under it.
        private void HideHologram(int index)
        {
            HUDManager hud = HUDManager.Instance;
            if (hud == null || hud.ScrapItemBoxes == null || (uint)index >= (uint)hud.ScrapItemBoxes.Length)
                return;

            ScrapItemHUDDisplay box = hud.ScrapItemBoxes[index];
            if (box == null || box.itemObjectContainer == null)
                return;

            box.itemObjectContainer.GetComponentsInChildren(true, _scratch);
            _hologram.Hide(_scratch);
        }
    }
}
