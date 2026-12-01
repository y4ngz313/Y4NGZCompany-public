using TMPro;
using UnityEngine;
using Y4NGZUI.Themes.Hairline;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The vitals' oxygen row on the glass: the Oxygen mod's level (<see cref="IVisorVitalsView.SetOxygen"/>) as the label
    /// <see cref="VisorFrameLayout.OxygenLabel"/>, the ten ticks and the percent on one line left of the utility slot
    /// (<see cref="VisorFrameHotbarBars.PlaceBesideUtility"/>), at its own levels and low threshold
    /// (<see cref="VisorFrameLayout.OxygenLow"/>): a low reading lights its lit ticks and number in the warning colour and
    /// stands the small warning triangle before the label. It draws (<see cref="Drawn"/>) while it has a reading, the
    /// vitals draw their lines and a frame hotbar on the glass draws its bars (<see cref="VisorFrameHotbarAttachment.DrawsBars"/>,
    /// whose parts it draws with) with a utility slot beside it; whatever that slot shows, its label, ticks and mark move
    /// only when the hotbar's count or fit changes, and its number's baseline steps with the digits shown. Its objects are
    /// made on its first draw, under the vitals' root in a canvas of their own, so they fade with the vitals and a new
    /// number re-batches only the row; the root is moved back by the vitals' pull (<see cref="ImmersiveFrame.Pin"/>), so the
    /// row stays beside the utility slot. Its label's width is measured then, as drawn in the vitals' font. Its box goes to
    /// the light and the ink registry under its own key.
    /// </summary>
    internal sealed class VisorFrameOxygenRow : IVisorHudLightOwner
    {
        private const int Slot = 0; // the reading's slot in _bars
        private const float RegionMargin = 8f;

        private readonly VisorFrameHotbarBars _bars = new VisorFrameHotbarBars(VisorFrameLayout.OxygenLitLevel,
            VisorFrameLayout.OxygenUnlitLevel, VisorFrameLayout.OxygenNumberLevel, VisorFrameLayout.OxygenLow);

        private Transform _parent; // the vitals' root while their lines draw, else null
        private CanvasGroup _group; // the vitals' group the row draws under
        private TMP_FontAsset _font;
        private float _inkLeft; // the utility slot's outline's ink left, part px
        private VisorFrameHotbarBar _bar;
        private VisorFrameLabel _label;
        private VisorHudLight _light;
        private VisorInk _visorInk;
        private bool _shows; // the vitals' alpha is above 0, as they last told
        private float _labelWidth; // the label's measured width, frame px, from its make
        private bool _changed; // the reading changed what the row draws since its last draw
        private VisorMeshPart[] _barParts; // the shown hotbar's bar parts while the row draws, else null
        private VisorFrameHotbarModel _row; // the shown hotbar's layout the row last followed
        private int _placedCount = -1;
        private float _placedScale = float.NaN;
        private VisorHotbarBarPlace _place;

        /// <summary>The visor draws the oxygen row; the vitals' claim on the Oxygen mod's own meter follows it.</summary>
        internal bool Drawn { get; private set; }

        /// <summary>
        /// The vitals drew their lines under <paramref name="parent"/>: the row's objects go there, its label and number take
        /// <paramref name="font"/>, its reach is measured from the utility slot's outline's ink left
        /// <paramref name="inkLeft"/>, part px, and its ink shows while <paramref name="shows"/> (the vitals' alpha is above
        /// 0) until <see cref="ShowsChanged"/>. Nothing is made before the row first draws.
        /// </summary>
        internal void Build(Transform parent, TMP_FontAsset font, float inkLeft, bool shows)
        {
            _parent = parent;
            _group = parent.GetComponent<CanvasGroup>();
            _font = font;
            _inkLeft = inkLeft;
            _shows = shows;
        }

        /// <summary>The alpha the row's ink shows at: the vitals' group's; 0 without a vitals root.</summary>
        public float LightAlpha => _group != null ? _group.alpha : 0f;

        /// <summary>The vitals' root went with the row's objects: forgets them and its drawn state, and leaves the light, the ink and the vitals' pull.</summary>
        internal void Drop()
        {
            if (_light != null)
                _light.Uncover(this);
            ImmersiveFrame.Unpin(this);
            _visorInk?.Clear(this);
            _light = null;
            _parent = null;
            _group = null;
            _bar = null;
            _label = null;
            _barParts = null;
            _row = null;
            _placedCount = -1;
            _placedScale = float.NaN;
            Drawn = false;
        }

        /// <summary>Oxygen's level as a charge, <see cref="VisorHotbarGauge.None"/> without a reading; the row draws it again only when its percent or kind changed.</summary>
        internal void Set(VisorHotbarGauge gauge)
        {
            if (_bars.Set(Slot, gauge))
                _changed = true;
        }

        /// <summary>
        /// Follows the reading and the frame hotbar on the glass, once a frame: draws, moves or hides the row when either
        /// changed; nothing at all while it has no reading and draws nothing.
        /// </summary>
        internal void Follow()
        {
            bool reading = _bars.Kind(Slot) == VisorHotbarGaugeKind.Charge;
            if (!reading && !Drawn)
                return;

            VisorFrameHotbarAttachment bar = reading && _parent != null ? VisorFrameHotbarAttachment.Shown : null;
            VisorFrameHotbarModel row = bar != null && bar.DrawsBars ? bar.Layout : null;
            bool drawn = row != null && row.UtilityAnchor(out _, out _, out _);
            bool redraw = _changed || drawn != Drawn;
            if (drawn && (!ReferenceEquals(row, _row) || row.Count != _placedCount || row.Scale != _placedScale))
            {
                _row = row;
                _placedCount = row.Count;
                _placedScale = row.Scale;
                redraw = true;
            }

            VisorMeshPart[] parts = drawn ? bar.BarParts : null;
            if (!ReferenceEquals(parts, _barParts))
            {
                _barParts = parts;
                _bars.SetMarkDrawn(parts != null && parts[VisorFrameHotbarBar.MarkPart] != null);
                redraw = true;
            }

            if (redraw)
                Draw(drawn);
        }

        internal void UseLight(VisorHudLight light)
        {
            _light = light;
            _bar?.UseLight(light);
            _label?.UseLight(light);
            ReportBox();
        }

        /// <summary>The frame's ink registry, or null; the row's box leaves the old one and shows in the new at once.</summary>
        internal void UseInk(VisorInk ink)
        {
            if (!ReferenceEquals(ink, _visorInk))
                _visorInk?.Clear(this);
            _visorInk = ink;
            ReportBox();
        }

        /// <summary>The vitals' alpha went to 0 or came back above it: the row's ink box follows.</summary>
        internal void ShowsChanged(bool shows)
        {
            _shows = shows;
            ReportBox();
        }

        // The label, the bar and the number at the row's place while it draws, at its resting levels (lit weight 1, full
        // fit), made on the first draw; hidden otherwise.
        private void Draw(bool drawn)
        {
            _changed = false;
            Drawn = drawn;
            if (drawn)
            {
                if (_bar == null)
                    Make();
                _bar.SetNumber(_bars, Slot);
                _bars.PlaceBesideUtility(_row, Slot, _inkLeft, _labelWidth, out _place);
                _bar.Draw(_bars, Slot, _place, 1f, 1f);
                _label.Place(_place.Left, VisorFrameHotbarBars.LabelBaseline(_place, _labelWidth), 0f, 0f);
                _label.Show(true);
            }
            else if (_bar != null)
            {
                _bar.Hide();
                _label.Show(false);
            }

            ReportBox();
        }

        private void Make()
        {
            RectTransform root = HairlineChrome.CreateRect(_parent, "OxygenRow");
            ImmersiveFrame.Pin(this, root, VisorFrameGroup.Vitals, stays: true);
            root.gameObject.AddComponent<Canvas>();
            _bar = new VisorFrameHotbarBar(root, _barParts, _font, null, _light);
            _label = new VisorFrameLabel(root, "OxygenLabel", _font, VisorFrameHotbarBars.NumberCap, VisorFrameLayout.OxygenNumberLevel,
                TextAlignmentOptions.BaselineLeft, ImmersiveStyle.Frame);
            _label.SetText(VisorFrameLayout.OxygenLabel);
            _labelWidth = _label.Measure();
            _label.UseLight(_light);
        }

        // The row's box (VisorFrameHotbarBars.RowBox), frame px: the ink's own while it draws and the vitals show, and the
        // light's cover grown by the margin while it draws; neither while it does not.
        private void ReportBox()
        {
            if (!Drawn)
            {
                _visorInk?.Clear(this);
                if (_light != null)
                    _light.Uncover(this);
                return;
            }

            VisorFrameHotbarBars.RowBox(_place, _labelWidth, out float left, out float top,
                out float right, out float bottom);
            if (_shows)
                _visorInk?.Report(this, left, top, right, bottom);
            else
                _visorInk?.Clear(this);
            _light?.Cover(this, left - RegionMargin, top - RegionMargin, right + RegionMargin, bottom + RegionMargin);
        }
    }
}
