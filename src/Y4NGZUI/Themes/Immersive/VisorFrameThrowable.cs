using TMPro;
using UnityEngine;
using Y4NGZUI.Themes.Hairline;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The frame hotbar's throwable slot on the glass (<see cref="VisorFrameThrowableModel"/>): the utility slot's two
    /// outlines (the plain one at rest, the selected one while held), the item's icon in the frame's colour
    /// (<see cref="VisorFrameSprite"/>'s ink copy), its count and the throw key's picture (<see cref="VisorFrameKeyCap"/>),
    /// under a canvas of its own inside the hotbar's root, so the row's group fades it. Taking it in hand or putting it
    /// away eases its held weight over <see cref="VisorSlotFade.Duration"/>: the outlines crossfade and the count and
    /// key brighten with it, at once while the slot or the row does not show. The hotbar attachment builds it with the
    /// row and drops it with the row's objects; it is a light member of its own, covering its box while it draws and
    /// nothing while it does not, and pulsing for a new item and as the throwable is taken in hand. It draws again only
    /// when the report, the icon,
    /// the key or the row's layout changes, and relights each frame its held weight moves.
    /// </summary>
    internal sealed class VisorFrameThrowable : IVisorHudLightMember
    {
        private const float RegionMargin = 8f;
        private const float PulseMargin = 3f;
        private const int Channel = 0;

        private readonly VisorFrameThrowableModel _model = new VisorFrameThrowableModel();
        private readonly VisorMeshGroup _outline;
        private readonly VisorMeshGroup _selected;
        private readonly float _outlineLevel; // the plain outline's own level
        private readonly float _selectedLevel; // the selected outline's own level
        private readonly VisorFrameBounds _parts; // both outlines, part px with y down
        private readonly VisorFrameBounds _ink; // the plain outline's ink, part px with y down
        private RectTransform _root;
        private CanvasGroup _group; // the hotbar's root group the slot draws under
        private VisorFrameMeshPair _outlinePair;
        private VisorFrameMeshPair _selectedPair;
        private VisorFrameSprite _icon;
        private VisorFrameLabel _count;
        private VisorFrameKeyCap _key;
        private VisorHudLight _light;
        private VisorHudPulseGate _gate;
        private VisorFrameHotbarModel _row;
        private Sprite _sprite;
        private string _keyLabel;
        private float _countWidth;
        private bool _drawn;
        private bool _primed; // a report arrived since the build: a later one may pulse
        private VisorFrameBounds _placed; // the outlines, frame px, at the last draw
        private VisorFrameBounds _covered; // everything drawn, frame px, at the last draw
        private VisorSlotFade _fade; // held
        private float _lit; // the held weight as last stepped: 0 at rest, 1 held

        /// <summary>The slot drawn from the utility slot's <paramref name="outline"/> and <paramref name="selected"/> outlines.</summary>
        internal VisorFrameThrowable(VisorMeshPart outline, VisorMeshPart selected)
        {
            _outline = new VisorMeshGroup(outline);
            _selected = new VisorMeshGroup(selected);
            _outlineLevel = outline.Level;
            _selectedLevel = selected.Level;
            _parts = VisorFrameBounds.Of(outline, -1).Union(VisorFrameBounds.Of(selected, -1));
            _ink = VisorFrameBounds.Of(outline, VisorMeshPart.InkBand);
        }

        /// <summary>The local player holds the throwable while the slot reports one.</summary>
        internal bool Held => _model.Shown && _model.Held;

        /// <summary>The held weight as last stepped, 0 at rest to 1 held: the spares dim by it.</summary>
        internal float HeldWeight => _lit;

        /// <summary>
        /// Builds the slot's objects under <paramref name="parent"/>, the hotbar's root, beside <paramref name="row"/>; its
        /// texts take <paramref name="font"/>, its key the <paramref name="sheet"/>. Joins the light and draws the last report.
        /// </summary>
        internal void Build(Transform parent, VisorFrameHotbarModel row, TMP_FontAsset font, Sprite sheet)
        {
            _row = row;
            _group = parent.GetComponent<CanvasGroup>();
            _root = HairlineChrome.CreateRect(parent, "Throwable");
            _root.gameObject.AddComponent<Canvas>();
            _outlinePair = VisorFrameMeshPair.Create(_root, "Outline", _outline);
            _selectedPair = VisorFrameMeshPair.Create(_root, "Selected", _selected);
            _outlinePair.Light.transform.SetAsLastSibling();
            _selectedPair.Light.transform.SetAsLastSibling();
            _icon = VisorFrameSprite.Create(_root, "Icon", ink: true);
            _count = VisorPaint.Label(_root, font, new VisorText
            {
                Text = "Count",
                Cap = VisorFrameThrowableModel.CountCap,
                Spacing = VisorFrameThrowableModel.CountSpacing,
                Align = VisorAlign.Left,
                Level = VisorFrameThrowableModel.CountLevel,
                Colour = ImmersiveStyle.Frame,
            });
            _key = new VisorFrameKeyCap(_root, "ThrowKey", font, sheet, null);
            _key.SetLabel(_keyLabel);
            _countWidth = 0f;
            _drawn = false;
            _primed = false;
            StepFade(false);
            VisorHudLight.Join(this);
            Draw();
        }

        /// <summary>Leaves the light and forgets the slot's objects, which went with the hotbar's root.</summary>
        internal void Drop()
        {
            if ((object)_root == null)
                return;

            VisorHudLight.Leave(this);
            _root = null;
            _group = null;
            _outlinePair = _selectedPair = null;
            _icon = null;
            _count = null;
            _key = null;
            _light = null;
            _row = null;
            _drawn = false;
        }

        /// <summary>
        /// The provider's report, once a frame; the slot draws again only when it changed, and pulses for a new item or as
        /// it is taken in hand. The held weight steps each call, easing while the slot draws and the row is
        /// <paramref name="visible"/>, else at once, and relights the slot while it moves.
        /// </summary>
        internal void Set(bool shown, Sprite icon, int count, bool held, bool visible)
        {
            bool wasHeld = Held;
            bool newIcon = !ReferenceEquals(icon, _sprite);
            bool changed = _model.Set(shown, count, held) | newIcon;
            _sprite = icon;
            bool relit = StepFade(visible && _drawn && _model.Shown);
            if (_root == null)
                return;

            if (changed)
            {
                Draw();
                if (_primed && (newIcon && icon != null || Held && !wasHeld))
                    Pulse();
                _primed = true;
            }
            else if (relit)
            {
                Light();
            }
        }

        /// <summary>The bound throw key's label, null or empty for none, kept for the next build; while built the slot draws again when its picture changed.</summary>
        internal void SetKey(string label)
        {
            _keyLabel = label;
            if (_root != null && _key.SetLabel(label))
                Draw();
        }

        /// <summary>The row's layout moved: the slot follows its anchor.</summary>
        internal void Follow()
        {
            if (_root != null)
                Draw();
        }

        /// <summary>The alpha the slot's ink shows at: the hotbar's group's; 0 without objects.</summary>
        public float LightAlpha => _group != null ? _group.alpha : 0f;

        public void UseLight(VisorHudLight light)
        {
            _light = light;
            if (_root == null)
                return;

            _outlinePair.UseLight(light);
            _selectedPair.UseLight(light);
            _icon.material = light != null ? light.GraphicMaterial : null;
            _count.UseLight(light);
            _key.UseLight(light);
            Cover();
        }

        private void Draw()
        {
            bool placed = VisorFrameThrowableModel.Place(_row, _ink.Left, _ink.Top, _ink.Right, _ink.Bottom, out VisorThrowablePlace place);
            bool drawn = _model.Shown && placed;
            _drawn = drawn;
            Light();
            if (!drawn)
            {
                _icon.Set(null, 0f, 0f);
                _count.Show(false);
                _key.Hide();
                Cover();
                return;
            }

            _outlinePair.Place(place.OriginX, place.OriginY, place.Shear, 1f);
            _selectedPair.Place(place.OriginX, place.OriginY, place.Shear, 1f);
            _placed = _parts.Placed(place.OriginX, place.OriginY, place.Shear, 1f);
            _icon.Place(place.IconX, place.IconY);
            _icon.Set(_sprite, place.IconBox, -place.Shear);
            _icon.color = VisorFrameSpriteInk.Tint(_model.IconLevelNow);

            if (_count.SetText(VisorHealthNumber.Text(_model.Count)))
                _countWidth = _count.Measure();
            _count.SetColour(_model.CountWarns ? ImmersiveStyle.Warning : ImmersiveStyle.Frame);
            _count.Place(place.TextX, place.CountBaseline, place.Shear, 0f);
            _count.Show(true);

            float right = place.TextX + _countWidth;
            float bottom = _placed.Bottom;
            if (_key.Shown)
            {
                _key.Draw(place.TextX, _key.Width, place.TextX, place.KeyBaseline, place.Shear);
                right = Mathf.Max(right, place.TextX + _key.Width);
                bottom = Mathf.Max(bottom, place.KeyBaseline + VisorFrameHotbarBars.KeyBelow
                    + Mathf.Max(0f, place.Shear * _key.Width));
            }
            else
            {
                _key.Hide();
            }

            float countTop = place.CountBaseline - VisorFrameThrowableModel.CountCap + Mathf.Min(0f, place.Shear * _countWidth);
            _covered = _placed.With(_placed.Left, Mathf.Min(_placed.Top, countTop), right, bottom);
            Cover();
        }

        // The held weight's look: the outlines crossfade (VisorFrameUtility.Outlines), the count and the key brighten.
        private void Light()
        {
            VisorFrameUtility.Outlines(_outlinePair, _selectedPair, _outlineLevel, _selectedLevel, _drawn, _lit);
            if (!_drawn)
                return;

            _count.SetLevel(_model.CountLevelAt(_lit));
            _key.SetInk(ImmersiveStyle.Frame, VisorFrameThrowableModel.KeyLevelAt(_lit));
        }

        // Steps the held weight toward Held, over VisorSlotFade.Duration when `ease`, else at once; true when it moved.
        private bool StepFade(bool ease)
        {
            float now = Time.unscaledTime;
            if (ease)
                _fade.Set(Held, now);
            else
                _fade.Snap(Held);

            float lit = _fade.Weight(now);
            if (lit == _lit)
                return false;
            _lit = lit;
            return true;
        }

        // The light's cover over the slot while it draws; an empty rectangle, which covers nothing, while it does not.
        private void Cover()
        {
            if (_light == null || _root == null)
                return;

            if (!_drawn)
            {
                _light.Cover(this, 0f, 0f, 0f, 0f);
                return;
            }

            _light.Cover(this, _covered.Left - RegionMargin, _covered.Top - RegionMargin, _covered.Right + RegionMargin,
                _covered.Bottom + RegionMargin);
        }

        private void Pulse()
        {
            if (_light == null || _root == null || !_drawn)
                return;
            _light.Pulse(this, Channel, 0, _placed.Left - PulseMargin, _placed.Top - PulseMargin, _placed.Right + PulseMargin,
                _placed.Bottom + PulseMargin, ref _gate);
        }
    }
}
