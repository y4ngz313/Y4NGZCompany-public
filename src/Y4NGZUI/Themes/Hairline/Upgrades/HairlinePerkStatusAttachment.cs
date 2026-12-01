using System;
using UnityEngine;
using UnityEngine.UI;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI.Themes.Shared;

namespace Y4NGZUI.Themes.Hairline
{
    /// <summary>
    /// #701: Hairline's hold on Y4NGZUpgrades' perk status row (<c>Y4NGZPerkStatus</c>, the Lone Wolf and
    /// Buddy System icons under its <c>Icons</c> child). Hairline hides the stock vitals and draws its own
    /// Vitals prefab in the host's Vitals group, so while that prefab is displayed the row docks beside its
    /// stamina ring (<c>Ring</c>, the prefab root while the ring is missing): the root's left-middle sits
    /// <see cref="DockGapPx"/> right of the ring's right-middle, sized in 1080p pixels as Upgrades authors
    /// it (the Hairline vitals take no scale setting). Docked, both icons take Hairline's Ink and the
    /// root's <c>CanvasGroup</c>, if it has one, is held opaque. Y4NGZUpgrades keeps the sprites, which
    /// icons show, their packing and the <c>Icons</c> offset.
    ///
    /// <para><b>Displayed.</b> The prefab is displayed while Y4NGZUI owns Vitals and its ring is active in
    /// the hierarchy. Once Vitals yields to another HUD mod (EladsHUD or LethalHUD,
    /// <c>HudKnownOwnerRegistration</c>) the ownership read turns false at once, before the stand-down
    /// destroys the prefab, and with no prefab nothing is drawn to dock to. Undisplayed, the row undocks:
    /// the parent, sibling index, placement, scale, icon colors and group alpha recorded at the dock go back,
    /// so Upgrades places and fades it by its own stock rule again. The next dock records them afresh.</para>
    ///
    /// <para><b>Parent.</b> Docked, the root sits under the host's <see cref="GameplayHudHost.PlayerInfoLayer"/>,
    /// never under the prefab instance: the vitals renderer destroys that instance on every re-attach and the
    /// root would go with it. The layer lives as long as the host, and the host is a child of the HUD canvas
    /// Upgrades built the row on, so the root keeps that canvas (and its world space, which the dock maths
    /// reads), draws above the prefab layer and fades with the host root's gate. No host, or a host on
    /// another canvas, undocks too.</para>
    ///
    /// <para>Re-checked on every <see cref="Refresh"/> (Upgrades calls it about four times a second, and at once
    /// when the visible icon set changes, while themed) and on the host's layout change, writing only on a dock, an undock or a move. Dispose
    /// undocks.</para>
    /// </summary>
    internal sealed class HairlinePerkStatusAttachment : HudAttachmentBase
    {
        // The gap between the ring's right edge and the first icon, in 1080p pixels: Upgrades' stock margin.
        private const float DockGapPx = 6f;

        private static readonly Vector2 Centre = new Vector2(0.5f, 0.5f);
        private static readonly Vector2 LeftMiddle = new Vector2(0f, 0.5f);

        private readonly RectTransform _root;
        // The HUD canvas the root was built on: only a host on it may take the root.
        private readonly Canvas _canvas;
        private readonly Image _loneWolf;
        private readonly Image _buddySystem;
        private readonly Action _onLayoutChanged;
        private GameplayHudHost _host;
        private RectTransform _vitals;
        private RectTransform _prefab;
        private RectTransform _ring;
        // What a dock changes, recorded when it docks: undocked, Upgrades moves and fades the row itself.
        private bool _docked;
        private RectSnapshot _stockRect;
        private CanvasGroupSnapshot _stockGroup;
        private Color _loneWolfColor;
        private Color _buddySystemColor;

        private HairlinePerkStatusAttachment(RectTransform root)
        {
            _root = root;
            _canvas = root.GetComponentInParent<Canvas>(true);
            _loneWolf = Icon(root, HairlineUpgradesHudLook.PerkStatusLoneWolf);
            _buddySystem = Icon(root, HairlineUpgradesHudLook.PerkStatusBuddySystem);
            _onLayoutChanged = Refresh;
            // #1882 (R2b): the HUD scale moves the ring (the prefab layer shrinks) but not this row's layer.
            HudScale.Changed += _onLayoutChanged;
            OnRestore(Undock);
            // The color-preset polish leaves the row to the theme until OnDisposed.
            UpgradesThemeCoverage.Register(root);
        }

        /// <summary>Attaches to <paramref name="root"/>; a failure part-way rolls back what it did and rethrows.</summary>
        internal static HairlinePerkStatusAttachment Attach(RectTransform root)
        {
            var attachment = new HairlinePerkStatusAttachment(root);
            try
            {
                attachment.Refresh();
            }
            catch
            {
                attachment.Dispose();
                throw;
            }

            return attachment;
        }

        /// <summary>Docks the root beside the displayed vitals prefab's ring, or undocks it while none is displayed.</summary>
        public override void Refresh()
        {
            if (IsDisposed || _root == null)
                return;

            GameplayHudHost host = GameplayHudHost.Instance;
            RectTransform layer = host != null ? host.PlayerInfoLayer : null;
            if (layer == null || host.SourceCanvas != _canvas)
            {
                Undock();
                return;
            }

            if (!ReferenceEquals(host, _host))
            {
                // A replaced host's teardown cleared its layout listeners; the new one needs this one again.
                _host = host;
                _vitals = null;
                GameplayHudHost.LayoutChanged -= _onLayoutChanged;
                GameplayHudHost.LayoutChanged += _onLayoutChanged;
            }

            RectTransform ring = DisplayedRing();
            if (ring == null)
            {
                Undock();
                return;
            }

            Dock(layer, ring);
        }

        private void Dock(RectTransform layer, RectTransform ring)
        {
            if (!_docked)
            {
                _docked = true;
                _stockRect = RectSnapshot.Capture(_root);
                _stockGroup = CanvasGroupSnapshot.Capture(_root.GetComponent<CanvasGroup>());
                _loneWolfColor = _loneWolf != null ? _loneWolf.color : default;
                _buddySystemColor = _buddySystem != null ? _buddySystem.color : default;
            }

            float pixel = HairlineChrome.LocalPer1080Px(layer);
            Rect box = ring.rect;
            Vector2 edge = layer.InverseTransformPoint(ring.TransformPoint(new Vector3(box.xMax, box.center.y, 0f)));
            // Centre-anchored, so the anchored position is the pivot's offset from the layer's centre.
            Vector2 position = new Vector2(edge.x + DockGapPx * pixel, edge.y) - layer.rect.center;
            var scale = new Vector3(pixel, pixel, 1f);

            if (_root.parent != layer)
                _root.SetParent(layer, false);
            if (_root.anchorMin != Centre)
                _root.anchorMin = Centre;
            if (_root.anchorMax != Centre)
                _root.anchorMax = Centre;
            if (_root.pivot != LeftMiddle)
                _root.pivot = LeftMiddle;
            if (_root.anchoredPosition != position)
                _root.anchoredPosition = position;
            if (_root.localScale != scale)
                _root.localScale = scale;

            // Upgrades mirrors the stock PlayerInfo fade into the group only under its stock parent; docked,
            // the host's gate fades the row instead.
            CanvasGroup group = _stockGroup.Target;
            if (group != null && group.alpha != 1f)
                group.alpha = 1f;
            Tint(_loneWolf);
            Tint(_buddySystem);
        }

        // Hands back everything the dock changed, as dispose does; the attachment stays bound.
        private void Undock()
        {
            if (!_docked)
                return;
            _docked = false;

            if (_loneWolf != null)
                _loneWolf.color = _loneWolfColor;
            if (_buddySystem != null)
                _buddySystem.color = _buddySystemColor;
            _stockGroup.Restore();
            _stockRect.Restore();
        }

        // The ring while Hairline displays the vitals prefab: Y4NGZUI owns Vitals (a yield to another HUD mod
        // reads false here before the stand-down destroys the prefab) and the ring is active.
        private RectTransform DisplayedRing()
        {
            if (!HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Vitals))
                return null;
            RectTransform ring = Ring();
            return ring != null && ring.gameObject.activeInHierarchy ? ring : null;
        }

        // The live vitals prefab is the Vitals group's last child (a re-attach appends the new instance before
        // the old one goes, as ClockRenderer reads its own group); its ring is looked up once per instance.
        private RectTransform Ring()
        {
            if (_vitals == null)
                _vitals = GameplayHudHost.PrefabParent(HudSurface.Vitals) as RectTransform;
            int count = _vitals != null ? _vitals.childCount : 0;
            RectTransform prefab = count > 0 ? _vitals.GetChild(count - 1) as RectTransform : null;
            if (prefab == null)
                return null;

            if (prefab != _prefab || _ring == null)
            {
                _prefab = prefab;
                _ring = prefab.Find(HudPrefabContract.VitalsPath.Ring) as RectTransform;
                if (_ring == null)
                    _ring = prefab;
            }

            return _ring;
        }

        private static Image Icon(RectTransform root, string path)
        {
            Transform icon = root.Find(path);
            return icon != null ? icon.GetComponent<Image>() : null;
        }

        private static void Tint(Image icon)
        {
            if (icon != null && icon.color != HairlineStyle.Ink)
                icon.color = HairlineStyle.Ink;
        }

        protected override void OnDisposed()
        {
            GameplayHudHost.LayoutChanged -= _onLayoutChanged;
            HudScale.Changed -= _onLayoutChanged;
            UpgradesThemeCoverage.Unregister(_root);
        }
    }
}
