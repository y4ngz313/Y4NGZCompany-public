using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI.Themes.Hairline;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// What the frame's surface attachments share. The stock view stays hidden by Core's hide-only claim, the
    /// claim Hairline's prefab holds (the root CanvasGroup and its HUDElement), taken in the attach and handed back in
    /// the dispose; a surface may claim its stock view its own way instead (<see cref="ClaimStock"/>). The surface draws
    /// under its own root and CanvasGroup on <see cref="ImmersiveFrame.Plane"/>, joins the light while its objects exist,
    /// drops them when the engine lets the layer go and builds them again on a new one. Dispose destroys its objects in
    /// that call, so no frame draws them beside the stock view it hands back.
    /// </summary>
    internal abstract class VisorFrameAttachment : HudSurfaceAttachment, IVisorHudLightMember, IVisorTurnOnMember, IHudFlickerMember
    {
        internal static readonly HudHideOnlyRenderer StockClaim = new HudHideOnlyRenderer(() => true);

        private readonly string _name;
        private List<VisorFrameAttachment> _owner;
        private HudSurfaceAttachment _stock;
        private RectTransform _root;
        private CanvasGroup _group;
        private Action _onBuilt;
        private Action _onDestroying;
        private bool _disposed;
        private float _alpha = 1f;
        private readonly VisorTurnOnPart _part;
        private readonly HudFlickerSurface _surface;
        private readonly VisorFrameGroup _fitGroup;
        private float _source = 1f;
        private bool _shows = true;

        protected VisorFrameAttachment(string name)
        {
            _name = name;
            _part = TurnOnPartOf(this);
            _surface = FlickerSurfaceOf(this);
            _fitGroup = FitGroupOf(this);
        }

        /// <summary>Not disposed, with its objects on the glass.</summary>
        internal bool Live => !_disposed && _root != null;

        /// <summary>The surface's own group on the glass; null without objects.</summary>
        internal CanvasGroup Group => _root != null ? _group : null;

        /// <summary>True while the surface's objects exist: every draw checks it first.</summary>
        protected bool Built => _root != null;

        /// <summary>
        /// True while the surface's alpha, as last set and scaled by the turn-on, is above 0: it shows something, or may. See
        /// <see cref="ShowsChanged"/>.
        /// </summary>
        protected bool Shows => _shows;

        /// <summary>
        /// Claims the stock view at <paramref name="stockRoot"/> for <paramref name="attachment"/>, builds its objects and
        /// lists it in <paramref name="owner"/>; null, and nothing claimed, without a root or a glass plane.
        /// </summary>
        internal static HudSurfaceAttachment Open(VisorFrameAttachment attachment, Transform stockRoot, List<VisorFrameAttachment> owner)
        {
            RectTransform plane = ImmersiveFrame.Plane;
            if (stockRoot == null || plane == null)
                return null;

            attachment._owner = owner;
            owner.Add(attachment);
            if (attachment._part != VisorTurnOnPart.None)
                VisorTurnOn.Join(attachment);
            if (attachment._surface != HudFlickerSurface.None)
                HudFlicker.Join(attachment);
            attachment._stock = attachment.ClaimStock(stockRoot);
            attachment._onBuilt = attachment.OnLayerBuilt;
            attachment._onDestroying = attachment.OnLayerDestroying;
            ImmersiveFrame.LayerBuilt += attachment._onBuilt;
            ImmersiveFrame.LayerDestroying += attachment._onDestroying;
            attachment.BuildRoot(plane);
            // A surface this one carries (the clock's compass) hides its stock view in the same call.
            HudPrefabAttachment.FollowCarriers();
            return attachment;
        }

        /// <summary>True while any of <paramref name="attachments"/> is <see cref="Live"/>.</summary>
        internal static bool AnyLive(List<VisorFrameAttachment> attachments)
        {
            for (int i = 0; i < attachments.Count; i++)
            {
                if (attachments[i].Live)
                    return true;
            }

            return false;
        }

        public override void Refresh() => _stock?.Refresh();

        public sealed override void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            _owner?.Remove(this);
            if (_part != VisorTurnOnPart.None)
                VisorTurnOn.Leave(this);
            if (_surface != HudFlickerSurface.None)
                HudFlicker.Leave(this);
            ImmersiveFrame.LayerBuilt -= _onBuilt;
            ImmersiveFrame.LayerDestroying -= _onDestroying;
            DropRoot();
            ReleaseOtherStock();
            HudSurfaceAttachment stock = _stock;
            _stock = null;
            stock?.Dispose();
            HudPrefabAttachment.FollowCarriers();
        }

        public abstract void UseLight(VisorHudLight light);

        /// <summary>The alpha the surface's ink shows at: its group's, after the source, the turn-on and the flicker; 0 without objects.</summary>
        public float LightAlpha => _root != null ? _group.alpha : 0f;

        /// <summary>
        /// The claim that keeps the stock view at <paramref name="stockRoot"/> hidden, refreshed by <see cref="Refresh"/>
        /// and disposed with the attachment; the default is Core's hide-only claim on the root.
        /// </summary>
        protected virtual HudSurfaceAttachment ClaimStock(Transform stockRoot) => StockClaim.Attach(stockRoot);

        /// <summary>Builds the surface's objects under <paramref name="root"/> and draws the data it last received.</summary>
        protected abstract void Build(RectTransform root);

        /// <summary>
        /// Hands back, once, at <see cref="Dispose"/>, any stock object the surface hides beyond the claimed view (the
        /// control tips' hold on Hairline's tip lines); the default hides none.
        /// </summary>
        protected virtual void ReleaseOtherStock()
        {
        }

        /// <summary>
        /// The surface's alpha 0..1 (NaN reads as 0), scaled by its part's turn-on level while the turn-on runs, then by the
        /// flicker multiplier of its surface (<see cref="HudFlicker"/>; 1 for a surface the flicker never dims), written on
        /// change and never while a holder suppresses its group. Whether it <see cref="Shows"/> follows the alpha before the
        /// flicker: a dip never hides a surface.
        /// </summary>
        protected void SetGroupAlpha(float alpha)
        {
            _source = alpha;
            alpha = VisorTurnOn.Apply(_part, alpha);
            _alpha = !(alpha > 0f) ? 0f : alpha > 1f ? 1f : alpha;
            bool shows = _alpha > 0f;
            if (shows != _shows)
            {
                _shows = shows;
                ShowsChanged();
                HudFlicker.PresenceChanged();
            }

            float written = _alpha * HudFlicker.Multiplier(_surface);
            if (_root == null || _group.alpha == written || HudSuppressionRegistry.IsSuppressed(_group))
                return;
            _group.alpha = written;
        }

        void IVisorTurnOnMember.ReapplyAlpha() => SetGroupAlpha(_source);

        HudFlickerSurface IHudFlickerMember.FlickerSurface => _surface;

        void IHudFlickerMember.ReapplyFlicker() => SetGroupAlpha(_source);

        bool IHudFlickerMember.FlickerShows => _shows && _root != null;

        private static VisorTurnOnPart TurnOnPartOf(VisorFrameAttachment attachment) => VisorTurnOnModel.PartOf(
            attachment is VisorFrameClockAttachment ? HudSurface.Clock
            : attachment is VisorFrameVitalsAttachment ? HudSurface.Vitals
            : attachment is VisorFramePerkAttachment ? HudSurface.Vitals
            : attachment is VisorFrameContractAttachment ? HudSurface.ContractCard
            : attachment is VisorFrameChatAttachment ? HudSurface.Chat
            : attachment is VisorFrameControlTipsAttachment ? HudSurface.ControlTips
            : attachment is VisorFrameHotbarAttachment ? HudSurface.Hotbar
            : ImmersiveSurfaceAttribute.Nothing);

        // The flicker surface whose multiplier the attachment's alpha takes; None for a surface the flicker never dims
        // (loading, boot line, quota, fired, desk sale, round end, reticle, scan).
        private static HudFlickerSurface FlickerSurfaceOf(VisorFrameAttachment attachment) =>
            attachment is VisorFrameVitalsAttachment ? HudFlickerSurface.Vitals
            : attachment is VisorFramePerkAttachment ? HudFlickerSurface.Perk
            : attachment is VisorFrameClockAttachment ? HudFlickerSurface.Clock
            : attachment is VisorFrameContractAttachment ? HudFlickerSurface.ContractCard
            : attachment is VisorFramePlanetCardAttachment ? HudFlickerSurface.MoonCard
            : attachment is VisorFrameHotbarAttachment ? HudFlickerSurface.Hotbar
            : attachment is VisorFrameChatAttachment ? HudFlickerSurface.Chat
            : attachment is VisorFrameControlTipsAttachment ? HudFlickerSurface.ControlTips
            : attachment is VisorFrameNotificationsAttachment ? HudFlickerSurface.Notices
            : attachment is VisorFrameScrapAttachment ? HudFlickerSurface.Pickup
            : HudFlickerSurface.None;

        // The side group whose pull moves the root (VisorFrameFit); None for a surface that keeps its place.
        private static VisorFrameGroup FitGroupOf(VisorFrameAttachment attachment) =>
            attachment is VisorFrameChatAttachment ? VisorFrameGroup.Chat
            : attachment is VisorFrameVitalsAttachment ? VisorFrameGroup.Vitals
            : attachment is VisorFramePerkAttachment ? VisorFrameGroup.Vitals
            : attachment is VisorFramePlanetCardAttachment ? VisorFrameGroup.MoonCard
            : attachment is VisorFrameContractAttachment ? VisorFrameGroup.ContractCard
            : attachment is VisorFrameControlTipsAttachment ? VisorFrameGroup.ControlTips
            : VisorFrameGroup.None;

        /// <summary>
        /// The surface's alpha went to 0 or came back above it: a surface that reports its ink box (<see cref="IVisorInkUser"/>)
        /// reports or clears it here. Called from <see cref="SetGroupAlpha"/>, with or without objects.
        /// </summary>
        protected virtual void ShowsChanged()
        {
        }

        /// <summary>The Hairline font, or vanilla's clock font when the bundle has none.</summary>
        protected static TMP_FontAsset Font()
        {
            HUDManager hud = HUDManager.Instance;
            return HairlineStyle.Font(hud != null && hud.clockNumber != null ? hud.clockNumber.font : null);
        }

        private void BuildRoot(RectTransform plane)
        {
            _root = HairlineChrome.CreateRect(plane, _name);
            ImmersiveFrame.Pin(this, _root, _fitGroup);
            _group = _root.gameObject.AddComponent<CanvasGroup>();
            _group.interactable = false;
            _group.blocksRaycasts = false;
            _group.alpha = _alpha * HudFlicker.Multiplier(_surface);
            Build(_root);
            VisorHudLight.Join(this);
            (this as IVisorInkUser)?.UseInk(ImmersiveFrame.Ink);
            HudFlicker.PresenceChanged();
        }

        private void DropRoot()
        {
            if ((object)_root == null)
                return;

            VisorHudLight.Leave(this);
            ImmersiveFrame.Unpin(this);
            if (_root != null)
                UnityEngine.Object.DestroyImmediate(_root.gameObject);
            _root = null;
            HudFlicker.PresenceChanged();
            _group = null;
            // The member forgets the light it left; its objects are gone, so nothing else changes.
            UseLight(null);
            (this as IVisorInkUser)?.UseInk(null);
        }

        private void OnLayerBuilt()
        {
            RectTransform plane = ImmersiveFrame.Plane;
            if (_disposed || _root != null || plane == null)
                return;
            // A root destroyed with an earlier layer leaves the light before the new one joins it.
            DropRoot();
            BuildRoot(plane);
            HudPrefabAttachment.FollowCarriers();
        }

        private void OnLayerDestroying()
        {
            if (_disposed || (object)_root == null)
                return;
            DropRoot();
            HudPrefabAttachment.FollowCarriers();
        }
    }
}
