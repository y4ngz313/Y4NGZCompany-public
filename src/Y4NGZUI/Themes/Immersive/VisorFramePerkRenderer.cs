using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI.Themes.Hairline;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// Draws <see cref="HudSurface.PerkStatus"/> on the Immersive frame: Y4NGZUpgrades' perk status icons as ink above the
    /// health track (<see cref="VisorFramePerkAttachment"/>). Only Upgrades' perk row root with an icon to mirror is taken,
    /// and only while the glass plane exists; any other root stays stock. The package hands it out only beside the frame's
    /// vitals.
    /// </summary>
    [ImmersiveSurface(HudSurface.PerkStatus)]
    internal sealed class VisorFramePerkRenderer : VisorFrameRenderer
    {
        private readonly List<VisorFrameAttachment> _attachments = new List<VisorFrameAttachment>(1);

        internal override bool HasLiveAttachment => VisorFrameAttachment.AnyLive(_attachments);

        public override HudSurfaceAttachment Attach(Transform root)
        {
            RectTransform icons = root != null && HairlineUpgradesHudLook.ClassifyRoot(root.name) == HairlineUpgradesHudRoot.PerkStatus
                ? VisorFramePerkAttachment.IconsOf(root)
                : null;
            return icons != null ? VisorFrameAttachment.Open(new VisorFramePerkAttachment(icons), root, _attachments) : null;
        }
    }

    /// <summary>
    /// The frame's perk row (<see cref="VisorPerkRowModel"/>). Upgrades keeps its row: which icons show (each icon's
    /// GameObject), their sprites, their order and the icon offset; the row mirrors them once a frame on
    /// <see cref="Canvas.willRenderCanvases"/>, after Upgrades' Update and the controller's vitals alpha, and finds the
    /// icons under Upgrades' <c>Icons</c> node again only when its child count changes. Each stock icon has one ink sprite
    /// with the icon edge at the vitals' icon level, the push-to-talk icon's look: a shown icon is placed only when its slot
    /// or the offset changed, its sprite is set again only when Upgrades' changed, so its ink copy is made once, and a
    /// hidden one is culled. The row's alpha is the vitals' (the Vitals sub-layer's, which carries the idle fade and HUD
    /// opacity) under the vitals' turn-on part. Upgrades' root stays where it is, hidden by Core's hide-only claim while the
    /// frame's vitals hold a live attachment (<see cref="VisorPerkRowModel.HidesStock"/>) and held hidden on every tick,
    /// since Upgrades writes the root's alpha; without those vitals the stock row is handed back at Upgrades' own alpha and
    /// the row draws nothing, and dispose hands it back so in the same call (<see cref="StockRow"/>).
    /// </summary>
    internal sealed class VisorFramePerkAttachment : VisorFrameAttachment, IVisorInkUser
    {
        // An icon's ink about its centre: half its box, the icon edge and one antialiased pixel.
        private const float Reach = VisorPerkRowModel.Box / 2f + ImmersiveStyle.IconEdgePx + 1f;
        private const float RegionMargin = 8f;

        private readonly RectTransform _icons; // Upgrades' Icons node, which goes with its root
        private List<Icon> _list = new List<Icon>(2); // by sibling index
        private bool[] _shown = new bool[0];
        private float[] _x = new float[0];
        private int _children = -1; // the Icons node's child count when the icons were last found
        private StockRow _stock;
        private RectTransform _row;
        private VisorHudLight _light;
        private VisorInk _visorInk;
        private Vector2 _offset;
        private int _shownCount;
        private float _left, _top, _right, _bottom; // the shown icons' ink, frame px
        private int _frame = -1;

        internal VisorFramePerkAttachment(RectTransform icons)
            : base("VisorFramePerkRow")
        {
            _icons = icons;
        }

        /// <summary>Upgrades' Icons node under <paramref name="root"/>: the parent of its Lone Wolf or Buddy System icon; null without either.</summary>
        internal static RectTransform IconsOf(Transform root)
        {
            Transform icon = root.Find(HairlineUpgradesHudLook.PerkStatusLoneWolf);
            if (icon == null)
                icon = root.Find(HairlineUpgradesHudLook.PerkStatusBuddySystem);
            return icon != null ? icon.parent as RectTransform : null;
        }

        public override void UseLight(VisorHudLight light)
        {
            _light = light;
            if (!Built)
            {
                // The sprites went with the root.
                _row = null;
                for (int i = 0; i < _list.Count; i++)
                    _list[i].Sprite = null;
                return;
            }

            Material material = light != null ? light.GraphicMaterial : null;
            for (int i = 0; i < _list.Count; i++)
                _list[i].Sprite.material = material;
            ReportBox();
        }

        public void UseInk(VisorInk ink)
        {
            if (!ReferenceEquals(ink, _visorInk))
                _visorInk?.Clear(this);
            _visorInk = ink;
            ReportBox();
        }

        protected override HudSurfaceAttachment ClaimStock(Transform stockRoot)
        {
            _stock = new StockRow(stockRoot);
            // The tick runs from here to the dispose, so the stock row's hand-back is followed while the row has no objects.
            Canvas.willRenderCanvases += Tick;
            return _stock;
        }

        protected override void ReleaseOtherStock() => Canvas.willRenderCanvases -= Tick;

        protected override void Build(RectTransform root)
        {
            _row = root;
            for (int i = 0; i < _list.Count; i++)
                MakeSprite(_list[i]);
            _shownCount = 0;
        }

        protected override void ShowsChanged() => ReportBox();

        private void Tick()
        {
            // Every call: a forced canvas update may run before Upgrades raises its root later in the frame.
            _stock.Hold();
            int frame = Time.frameCount;
            if (frame == _frame || !Built)
                return;

            _frame = frame;
            bool draws = VisorPerkRowModel.Draws(_icons != null, ImmersiveSurfaces.Live.Carries(HudSurface.Vitals));
            if (draws)
                Follow();
            SetGroupAlpha(draws ? VitalsAlpha() : 0f);
        }

        // Which of Upgrades' icons show, their order and the offset, read now: each shown icon's sprite set and, when its slot
        // or the offset changed, placed; the box measured again when an icon moved, showed or hid.
        private void Follow()
        {
            bool changed = false;
            if (_icons.childCount != _children)
            {
                Discover();
                changed = true;
            }

            int count = _list.Count;
            for (int i = 0; i < count; i++)
            {
                Image image = _list[i].Image;
                bool shown = image != null && image.gameObject.activeInHierarchy && image.sprite != null;
                _shown[i] = shown;
                _x[i] = shown ? image.rectTransform.anchoredPosition.x : 0f;
            }

            Vector2 offset = _icons.anchoredPosition;
            bool moved = offset != _offset;
            _offset = offset;
            for (int i = 0; i < count; i++)
            {
                Icon icon = _list[i];
                int slot = VisorPerkRowModel.Slot(i, _shown, _x, count);
                if (slot < 0)
                {
                    if (icon.Slot >= 0)
                    {
                        Show(icon.Sprite, false);
                        icon.Slot = -1;
                        changed = true;
                    }

                    continue;
                }

                icon.Sprite.Set(icon.Image.sprite, VisorPerkRowModel.Box, 0f);
                if (slot == icon.Slot && !moved)
                    continue;

                VisorPerkRowModel.Place(slot, offset.x, offset.y, VisorFrameLayout.TopLineShift, out icon.X, out icon.Y);
                icon.Sprite.Place(icon.X, icon.Y);
                if (icon.Slot < 0)
                    Show(icon.Sprite, true);
                icon.Slot = slot;
                changed = true;
            }

            if (changed)
                Measure();
        }

        // Upgrades' icons: each child of the Icons node with an Image, in sibling order. An image already known keeps its
        // sprite and that sprite's ink copy; the sprite of one that went is destroyed.
        private void Discover()
        {
            _children = _icons.childCount;
            var found = new List<Icon>(_children);
            for (int i = 0; i < _children; i++)
            {
                Image image = _icons.GetChild(i).GetComponent<Image>();
                if (image == null)
                    continue;

                int known = _list.FindIndex(seen => seen.Image == image);
                Icon icon;
                if (known >= 0)
                {
                    icon = _list[known];
                    _list.RemoveAt(known);
                }
                else
                {
                    icon = new Icon(image);
                    MakeSprite(icon);
                }

                found.Add(icon);
            }

            for (int i = 0; i < _list.Count; i++)
            {
                if (_list[i].Sprite != null)
                    Object.DestroyImmediate(_list[i].Sprite.gameObject);
            }

            _list = found;
            _shown = new bool[found.Count];
            _x = new float[found.Count];
        }

        // The icon's ink sprite under the row, culled until the icon is placed.
        private void MakeSprite(Icon icon)
        {
            VisorFrameSprite sprite = VisorFrameSprite.Create(_row, "PerkIcon", ink: true);
            sprite.color = VisorFrameSpriteInk.Tint(VisorVitalsTexts.IconLevel);
            sprite.material = _light != null ? _light.GraphicMaterial : null;
            Show(sprite, false);
            icon.Sprite = sprite;
            icon.Slot = -1;
        }

        // The shown icons' ink, frame px: their boxes are upright squares, so the extremes of their centres bound it.
        private void Measure()
        {
            float left = float.MaxValue, top = float.MaxValue, right = float.MinValue, bottom = float.MinValue;
            _shownCount = 0;
            for (int i = 0; i < _list.Count; i++)
            {
                Icon icon = _list[i];
                if (icon.Slot < 0)
                    continue;
                _shownCount++;
                left = Mathf.Min(left, icon.X);
                right = Mathf.Max(right, icon.X);
                top = Mathf.Min(top, icon.Y);
                bottom = Mathf.Max(bottom, icon.Y);
            }

            _left = left - Reach;
            _top = top - Reach;
            _right = right + Reach;
            _bottom = bottom + Reach;
            ReportBox();
        }

        // The shown icons' box: the ink's own while the row shows, and the light's cover grown by the margin, as the vitals
        // report theirs; none while no icon shows.
        private void ReportBox()
        {
            if (!Built || _shownCount == 0)
            {
                _visorInk?.Clear(this);
                _light?.Uncover(this);
                return;
            }

            if (Shows)
                _visorInk?.Report(this, _left, _top, _right, _bottom);
            else
                _visorInk?.Clear(this);
            _light?.Cover(this, _left - RegionMargin, _top - RegionMargin, _right + RegionMargin, _bottom + RegionMargin);
        }

        // Shows or culls an icon's sprite as the vitals' push-to-talk icon is: culling keeps the ink copy, and a sprite set or
        // copied while culled is queued for its rebuild when it shows.
        private static void Show(VisorFrameSprite sprite, bool shown)
        {
            CanvasRenderer renderer = sprite.canvasRenderer;
            if (renderer.cull != shown)
                return;
            renderer.cull = !shown;
            if (shown)
                sprite.OnCullingChanged();
        }

        // The vitals' own alpha input: the Vitals sub-layer's. Without that layer the controller hands the vitals its own
        // ease, which runs to vanilla's vitals target through the idle fade with HUD opacity: the row takes that target.
        private static float VitalsAlpha()
        {
            CanvasGroup layer = GameplayHudHost.PrefabLayerGroup(HudSurface.Vitals);
            if (layer != null)
                return layer.alpha;
            HUDManager hud = HUDManager.Instance;
            return HudOpacity.Apply(VanillaHudElementAlpha.Intended(hud != null ? hud.PlayerInfo : null, 1f));
        }

        // Core's hide-only claim on Upgrades' root, carried by the frame's vitals: their attach and drop move it in that
        // call. A hand-back restores the alpha the claim found when it first hid the root, and Upgrades writes the root's
        // alpha only when the vitals' alpha changes, so each hand-back is owed Upgrades' own value
        // (VisorPerkRowModel.OwesStockAlpha), PlayerInfo's alpha or 1 without a HUD, written once no holder holds the root.
        // Hold runs every tick, Refresh on Upgrades' refresh, and Dispose hands the root back in that call.
        private sealed class StockRow : HudSurfaceAttachment
        {
            private static readonly HudHideOnlyRenderer Claim =
                new HudHideOnlyRenderer(() => VisorPerkRowModel.HidesStock(ImmersiveSurfaces.Live.Carries(HudSurface.Vitals)));

            private readonly HudSurfaceAttachment _claim;
            private readonly HudPrefabAttachment _held;
            private readonly CanvasGroup _group;
            private bool _hid;
            private bool _owed;

            internal StockRow(Transform root)
            {
                _claim = Claim.Attach(root);
                _held = _claim as HudPrefabAttachment;
                _group = root.GetComponent<CanvasGroup>();
                _hid = HudHideOnlyRenderer.Hides(_claim);
            }

            internal void Hold()
            {
                _held?.HoldStock();
                Track(HudHideOnlyRenderer.Hides(_claim));
            }

            public override void Refresh()
            {
                _claim.Refresh();
                Track(HudHideOnlyRenderer.Hides(_claim));
            }

            public override void Dispose()
            {
                _claim.Dispose();
                Track(false);
            }

            private void Track(bool hides)
            {
                _owed = VisorPerkRowModel.OwesStockAlpha(_owed, _hid, hides);
                _hid = hides;
                if (!_owed || _group == null || HudSuppressionRegistry.IsSuppressed(_group))
                    return;

                _owed = false;
                HUDManager hud = HUDManager.Instance;
                CanvasGroup vitals = hud != null && hud.PlayerInfo != null ? hud.PlayerInfo.canvasGroup : null;
                _group.alpha = vitals != null ? vitals.alpha : 1f;
            }
        }

        // One of Upgrades' icons and the ink sprite that draws it: the slot it was last placed in (-1 while culled) and its
        // centre there, frame px.
        private sealed class Icon
        {
            internal readonly Image Image;
            internal VisorFrameSprite Sprite;
            internal int Slot = -1;
            internal float X;
            internal float Y;

            internal Icon(Image image)
            {
                Image = image;
            }
        }
    }
}
