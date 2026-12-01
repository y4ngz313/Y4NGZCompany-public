using System.Collections.Generic;
using TMPro;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI.Themes.Hairline;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>Draws <see cref="HudSurface.Hotbar"/> on the Immersive frame: the slot row over the chin.</summary>
    [ImmersiveSurface(HudSurface.Hotbar)]
    internal sealed class VisorFrameHotbarRenderer : VisorFrameRenderer
    {
        private readonly List<VisorFrameAttachment> _attachments = new List<VisorFrameAttachment>(1);

        internal override bool HasLiveAttachment => VisorFrameAttachment.AnyLive(_attachments);

        public override HudSurfaceAttachment Attach(Transform root) =>
            VisorFrameAttachment.Open(new VisorFrameHotbarAttachment(this), root, _attachments);
    }

    /// <summary>
    /// The frame's hotbar (<see cref="IHudHotbarView"/>, fed by <c>HotbarRenderer</c> through <c>HotbarPrefabRow.Replay</c>
    /// as Hairline's prefab is): one cell per unlocked slot over the chin line (<see cref="VisorFrameHotbarModel"/>), each
    /// drawn at its lit weight (<see cref="VisorSlotFades"/>), which eases to 1 for the selected cell and to 0 for every
    /// other over <see cref="VisorSlotFade.Duration"/>: toward 1 a cell grows brighter and wider with a hot halo and a
    /// dark fill, its icon brighter. Each slot's item icon is fitted
    /// and leaned in its cell and drawn in the frame's colour from its brightness (<see cref="VisorFrameSprite"/>'s ink
    /// copy), a cap tick and tail past each end of the row, HANDS FULL above it, and over the held slot, while its item
    /// has a gauge (<see cref="VisorHotbarGauge.OfItem"/>: an ammo provider's gun, a stock shotgun, a battery), its charge
    /// or ammo bar with its number and the provider's spare rounds in the cell's corner, fading in and out with the slot's
    /// lit weight, and over the lit flashlight in the pocket at the held weight (its icon at rest); a chainsaw's pull prompt shows over any slot, without its spare while the slot rests
    /// (<see cref="SetSlotGauge"/>, <see cref="VisorHotbarGauge.Readout"/>, <see cref="VisorFrameHotbarBars"/>), drawn on
    /// a canvas of their own and only while the
    /// bundle holds the bar parts; while they draw (<see cref="DrawsBars"/>), vanilla's battery readout (its icon, its
    /// meter and the unlit gauge, <see cref="VisorBatteryStock"/>) is hidden and handed back when the row leaves the glass
    /// or the attachment goes, and the vitals' utility slot draws its
    /// own bar from the same parts. Past the right tail the provider's throwable slot draws (<see cref="SetThrowable"/>,
    /// <see cref="VisorFrameThrowable"/>), with the bound keys' pictures (<see cref="SetKeys"/>); while the bars and both
    /// outlines draw, it claims the provider's readout (<see cref="DrawsReadout"/>, <c>HotbarReadout</c>) from its build
    /// until its objects go. Its alpha is the Hotbar sub-layer's (<see cref="SetAlpha"/>), so vanilla's ping fade, HUD
    /// opacity and every hold reach it as they reach Hairline's prefab; the bars have no alpha of their own. The mesh
    /// rebuilds only when the count, the selection or the fit changes or a cell's weight moves, and a bar, a spare or the
    /// throwable slot only when what it shows changes too; a moving weight relights only its slot's icon, bar and spare levels,
    /// and a moving throwable held weight the throwable slot and the spares, placing nothing. HANDS FULL steps down only
    /// while a bar or prompt would crowd it
    /// (<see cref="VisorFrameHotbarBars.HandsShift"/>). A new selection pulses its cell and HANDS FULL pulses as it
    /// shows. The one whose row is on the glass is <see cref="Shown"/>: the vitals' utility slot sits beside its row and
    /// fades with it.
    /// </summary>
    internal sealed class VisorFrameHotbarAttachment : VisorFrameAttachment, IHudHotbarView, IHotbarReadoutView, IVisorInkUser
    {
        private const int Slots = VisorFrameHotbarModel.MaxSlots;
        private const int SelectionChannel = 0;
        private const int HandsFullChannel = 1;
        private const int TailSteps = 12;
        private const float RegionMargin = 8f;
        private const float PulseMargin = 3f;
        private const string SheetName = "hud-sprites";

        private readonly object _renderer; // the Hotbar renderer that made it, for the readout's claim
        private readonly VisorFrameHotbarModel _model = new VisorFrameHotbarModel();
        private readonly VisorFrameHotbarBars _bars = new VisorFrameHotbarBars();
        private readonly VisorFrameHotbarBar[] _barViews = new VisorFrameHotbarBar[Slots];
        private readonly VisorFrameLabel[] _spareLabels = new VisorFrameLabel[Slots];
        private readonly VisorFrameStrokes _strokes = new VisorFrameStrokes();
        private readonly Sprite[] _sprites = new Sprite[Slots];
        private readonly VisorFrameSprite[] _icons = new VisorFrameSprite[Slots];
        private readonly VisorHudPulseGate[] _cellGates = new VisorHudPulseGate[Slots];
        private readonly VisorSlotFades _fades = new VisorSlotFades(); // the cells' lit weights
        private VisorHudPulseGate _handsGate;
        private VisorFrameInk _glow;
        private VisorFrameInk _ink;
        private VisorFrameLabel _handsFull;
        private RectTransform _barRoot;
        // The bar parts, copied on the first build and kept for the attachment's life; null without them: no bar draws.
        private VisorMeshPart[] _barParts;
        private bool _barPartsCopied;
        // The throwable slot, made on the first build from the utility slot's outlines and only with the bar parts; null
        // when any of them is missing, and then the provider's readout (spares, prompts, the throwable) is not this hotbar's.
        private VisorFrameThrowable _throwable;
        private bool _throwableMade;
        private Sprite _sheet; // the sprite sheet the keys are cut from, fetched at each build; null without it
        private string _reload; // the bound reload key's label a pull prompt shows
        private float _throwHeld; // the throwable's held weight, which the spares dim by
        private VisorStockLeaves _stockBattery; // vanilla's battery readout (icon, meter, unlit gauge), claimed while the bars draw
        private VisorHudLight _light;
        private VisorInk _visorInk;
        private float _handsShift; // HANDS FULL's step down as last placed
        private int _drawnVersion;

        /// <param name="renderer">The Hotbar renderer that made it: the readout's claim names it.</param>
        internal VisorFrameHotbarAttachment(object renderer)
            : base("VisorFrameHotbar")
        {
            _renderer = renderer;
        }

        /// <summary>The hotbar whose row is on the glass, the last one built; null while none is.</summary>
        internal static VisorFrameHotbarAttachment Shown { get; private set; }

        /// <summary>The row's layout, which the utility slot's anchor follows (<see cref="VisorFrameHotbarModel.UtilityAnchor"/>).</summary>
        internal VisorFrameHotbarModel Layout => _model;

        /// <summary>The row's live alpha, a hold's included; 0 without objects.</summary>
        internal float Alpha => Group != null ? Group.alpha : 0f;

        /// <summary>
        /// The bars draw (<see cref="VisorFrameHotbarBars.BarsDrawn"/>): this hotbar is live and holds the bar parts. The
        /// cells' bars, the utility slot's bar, the vitals' oxygen row and the hidden battery readout all follow it.
        /// </summary>
        internal bool DrawsBars => VisorFrameHotbarBars.BarsDrawn(Live, _barParts != null);

        /// <summary>
        /// The ammo provider's readout draws: the bars draw (<see cref="DrawsBars"/>) and the throwable slot was made, which
        /// it is only with the bar parts and both outlines. Read on demand, never per paint here; alpha does not enter it.
        /// </summary>
        public bool DrawsReadout => DrawsBars && _throwable != null;

        /// <summary>The bar parts this hotbar copied, which the utility slot's bar and the vitals' oxygen row draw from too; null without them.</summary>
        internal VisorMeshPart[] BarParts => _barParts;

        public void SetSlotCount(int unlocked)
        {
            VisorHudLight.Follow();
            _model.SetSlotCount(unlocked);
            if (Built)
                Redraw();
        }

        public void SetSlot(int index, Sprite icon, bool selected)
        {
            if ((uint)index < Slots)
                _sprites[index] = icon;
            int pulse = _model.SetSlot(index, selected);
            if (!Built)
                return;

            Redraw();
            if ((uint)index < Slots)
                DrawIcon(index);
            if (pulse < 0 || _light == null)
                return;

            VisorFrameCell cell = _model.Cell(pulse);
            _model.CellTop(pulse, out float topLeft, out float topRight);
            _light.Pulse(this, SelectionChannel, pulse,
                cell.Left - PulseMargin, Mathf.Min(topLeft, topRight) - PulseMargin,
                cell.Right + PulseMargin, Mathf.Max(cell.BottomLeftY, cell.BottomRightY) + PulseMargin,
                ref _cellGates[pulse]);
        }

        public void SetHandsFull(bool full)
        {
            bool rose = _model.SetHandsFull(full);
            if (!Built)
                return;

            _handsFull.Show(full);
            if (!rose || _light == null)
                return;

            float baseline = _model.HandsFullBaseline() + _handsShift;
            float half = _model.HandsWidth / 2f;
            _light.Pulse(this, HandsFullChannel, 0,
                VisorFrameLayout.CentreX - half - PulseMargin, baseline - VisorFrameHotbarModel.HandsFullCap - PulseMargin,
                VisorFrameLayout.CentreX + half + PulseMargin, baseline + PulseMargin,
                ref _handsGate);
        }

        /// <summary>
        /// The Hotbar sub-layer's alpha as <c>HotbarRenderer</c> fades and holds it, once a frame after the replay: it also
        /// steps the cells' lit weights and redraws the cells whose weight moved.
        /// </summary>
        internal void SetAlpha(float alpha)
        {
            SetGroupAlpha(alpha);
            if (StepFades() && Built)
                Relight();
        }

        /// <summary>
        /// Slot <paramref name="index"/>'s gauge, read from its item (an index outside 0..7 is ignored), its spare rounds
        /// with it, of which the slot shows only its <see cref="VisorHotbarGauge.Readout"/> while it is held or easing from
        /// held, or while <paramref name="pocketLit"/> (its item is the local player's lit pocketed flashlight) holds it at
        /// the held weight (<see cref="VisorSlotFades.Shows"/>, <see cref="VisorSlotFades.BarLit"/>); its bar or prompt
        /// redraws only when what it shows changed, its spare likewise, so a resting slot costs nothing.
        /// </summary>
        internal void SetSlotGauge(int index, VisorHotbarGauge gauge, bool pocketLit)
        {
            if ((uint)index >= Slots)
                return;

            bool pinned = _fades.SetPocketLit(index, pocketLit);
            gauge = gauge.Readout(_fades.Shows(index));
            bool bar = _bars.Set(index, gauge);
            bool spare = _bars.SetSpare(index, gauge.Spare);
            if (!Built || !(bar || spare || pinned))
                return;

            if (spare)
                DrawSpare(index);
            if (!(bar || pinned))
                return;

            DrawBar(index);
            PlaceHandsFull();
            ReportBox();
        }

        /// <summary>
        /// The ammo provider's throwable, once a frame: <paramref name="shown"/> while it reports one, its
        /// <paramref name="icon"/>, the <paramref name="count"/> carried and whether the local player <paramref name="held"/>
        /// it; the slot draws again only when this changed, and the spares dim by its held weight as that moves, which
        /// eases only while the row shows.
        /// </summary>
        internal void SetThrowable(bool shown, Sprite icon, int count, bool held)
        {
            _throwable?.Set(shown, icon, count, held, Shows);
            float throwHeld = _throwable != null ? _throwable.HeldWeight : 0f;
            if (throwHeld == _throwHeld)
                return;

            _throwHeld = throwHeld;
            if (!Built)
                return;
            for (int i = 0; i < Slots; i++)
                _spareLabels[i]?.SetLevel(_bars.SpareLevel(i, throwHeld, _fades.Lit(i)));
        }

        /// <summary>
        /// The bound reload and throw keys' labels, without brackets, null or empty for none; a pull prompt or the
        /// throwable slot draws again only when its key's picture changed (a label, the pad or the sheet).
        /// </summary>
        internal void SetKeys(string reload, string throwKey)
        {
            _reload = reload;
            _throwable?.SetKey(throwKey);
            if (!Built || _barParts == null)
                return;

            bool drew = false;
            for (int i = 0; i < _model.Count; i++)
            {
                VisorFrameHotbarBar bar = _barViews[i];
                if (bar != null && _bars.Kind(i) == VisorHotbarGaugeKind.Pull && bar.SetKey(reload))
                {
                    DrawBar(i);
                    drew = true;
                }
            }

            if (!drew)
                return;
            PlaceHandsFull();
            ReportBox();
        }

        /// <summary>Re-hides the stock row and, while the bars draw, vanilla's battery readout.</summary>
        public override void Refresh()
        {
            base.Refresh();
            _stockBattery?.Refresh();
        }

        public override void UseLight(VisorHudLight light)
        {
            _light = light;
            if (!Built)
            {
                // The objects went: the row is off the glass, the bars' and the throwable's graphics with it, the readout
                // is the provider's again, and so is the battery readout vanilla's.
                if (ReferenceEquals(Shown, this))
                    Shown = null;
                HotbarReadout.Release(this);
                _throwable?.Drop();
                System.Array.Clear(_barViews, 0, Slots);
                System.Array.Clear(_spareLabels, 0, Slots);
                _barRoot = null;
                HideStockBattery(false);
                return;
            }

            Material graphic = light != null ? light.GraphicMaterial : null;
            _ink.material = graphic;
            for (int i = 0; i < Slots; i++)
                _icons[i].material = graphic;
            _handsFull.UseLight(light);
            for (int i = 0; i < Slots; i++)
            {
                _barViews[i]?.UseLight(light);
                _spareLabels[i]?.UseLight(light);
            }

            ReportBox();
        }

        protected override void Build(RectTransform root)
        {
            _glow = VisorFrameInk.Create(root, "Glow", _strokes, true);
            _ink = VisorFrameInk.Create(root, "Ink", _strokes, false);
            _glow.CostPart = _ink.CostPart = VisorFrameCost.HotbarMesh;
            for (int i = 0; i < Slots; i++)
                _icons[i] = VisorFrameSprite.Create(root, "Icon", ink: true);
            _handsFull = new VisorFrameLabel(root, "HandsFull", Font(), VisorFrameHotbarModel.HandsFullCap,
                VisorFrameLayout.SelectedLevel, TextAlignmentOptions.Baseline, ImmersiveStyle.Frame);
            _handsFull.SetText(VisorFrameHotbarModel.HandsFullText);
            _model.SetHandsWidth(_handsFull.Measure());
            _handsFull.Show(_model.HandsFull);
            if (!_barPartsCopied)
            {
                _barPartsCopied = true;
                _barParts = VisorFrameHotbarBar.CopyParts();
                _bars.SetMarkDrawn(_barParts != null && _barParts[VisorFrameHotbarBar.MarkPart] != null);
            }

            if (!_throwableMade)
            {
                _throwableMade = true;
                VisorMeshPart outline = ImmersiveThemePackage.Part(ImmersiveThemePackage.UtilityOutline);
                VisorMeshPart selected = ImmersiveThemePackage.Part(ImmersiveThemePackage.UtilitySelected);
                _throwable = _barParts != null && outline != null && selected != null ? new VisorFrameThrowable(outline, selected) : null;
            }

            UiThemeBundle.TryGetSprite(HudTheme.Immersive, SheetName, out _sheet);
            // The bars draw under a canvas of their own, so a new number re-batches only it; the row's group still fades it.
            _barRoot = _barParts != null ? HairlineChrome.CreateRect(root, "Bars") : null;
            if (_barRoot != null)
                _barRoot.gameObject.AddComponent<Canvas>();
            System.Array.Clear(_barViews, 0, Slots);
            System.Array.Clear(_spareLabels, 0, Slots);
            _throwable?.Build(root, _model, Font(), _sheet);
            HideStockBattery(DrawsBars);
            _fades.Snap();
            _drawnVersion = int.MinValue;
            Shown = this;
            Redraw();
            HotbarReadout.Claim(this, _renderer);
        }

        // The row's strokes, icons, bars and text placement, when the layout or selection moved since the last draw; the
        // cells' weights step first, so a new selection draws at its weight now.
        private void Redraw()
        {
            if (_model.Version == _drawnVersion)
                return;
            _drawnVersion = _model.Version;

            StepFades();
            DrawStrokes();
            for (int i = 0; i < Slots; i++)
                DrawIcon(i);
            for (int i = 0; i < Slots; i++)
            {
                DrawBar(i);
                DrawSpare(i);
            }

            _handsShift = _barParts != null ? _bars.HandsShift(_model) : 0f;
            _handsFull.Place(VisorFrameLayout.CentreX, _model.HandsFullBaseline() + _handsShift, 0f, 0f);
            _throwable?.Follow();
            ReportBox();
        }

        // The cells' weights moved with the layout and selection as drawn: the strokes again (one mesh for the row), and
        // the icon, bar and spare levels of the slots that moved, nothing placed.
        private void Relight()
        {
            DrawStrokes();
            for (int i = 0; i < _model.Count; i++)
            {
                if (!_fades.Changed(i))
                    continue;

                TintIcon(i);
                VisorFrameHotbarBar bar = _barViews[i];
                if (bar != null && _bars.Shows(_model, i))
                    bar.Light(_bars, i, _fades.BarLit(i));
                _spareLabels[i]?.SetLevel(_bars.SpareLevel(i, _throwHeld, _fades.Lit(i)));
            }
        }

        // The cells' lit weights stepped to now; true when one below the count moved.
        private bool StepFades() => _fades.Step(_model.Count, _model.Selected, Time.unscaledTime);

        // Every cell and both caps into the strokes, and both graphics redraw them.
        private void DrawStrokes()
        {
            _strokes.Clear();
            for (int i = 0; i < _model.Count; i++)
                DrawCell(i);
            if (_model.Count > 0)
            {
                DrawCap(_model.LeftCap);
                DrawCap(_model.RightCap);
            }

            _glow.SetVerticesDirty();
            _ink.SetVerticesDirty();
        }

        // Cell `index` at its lit weight: its dark fill while it has any alpha, its line's level and width and its hot halo.
        private void DrawCell(int index)
        {
            VisorFrameCell cell = _model.Cell(index);
            _model.CellTop(index, out float topLeft, out float topRight);
            float lit = _fades.Lit(index);
            byte fill = VisorSlotFade.FillAlpha(lit);
            if (fill > 0)
            {
                _strokes.BeginFill(new Color32(0, 0, 0, fill));
                _strokes.FillColumn(cell.Left, topLeft, cell.BottomLeftY);
                _strokes.FillColumn(cell.Right, topRight, cell.BottomRightY);
                _strokes.EndFill();
            }

            float level = VisorSlotFade.CellLevel(lit);
            _strokes.Begin();
            _strokes.Point(cell.Left, cell.BottomLeftY, level);
            _strokes.Point(cell.Left, topLeft, level);
            _strokes.Point(cell.Right, topRight, level);
            _strokes.Point(cell.Right, cell.BottomRightY, level);
            _strokes.End(VisorSlotFade.LineWidth(lit), true, ImmersiveStyle.Frame, lit);
        }

        private void DrawCap(VisorFrameCap cap)
        {
            _strokes.Line(cap.X, cap.Y, cap.X, cap.TickTop, VisorFrameLayout.CapLevel, VisorFrameLayout.LineWidth, ImmersiveStyle.Frame);
            _strokes.Begin();
            for (int k = 0; k <= TailSteps; k++)
            {
                VisorFrameLayout.TailPoint(cap, k / (float)TailSteps, out float x, out float y, out float level);
                _strokes.Point(x, y, level);
            }

            _strokes.End(VisorFrameLayout.LineWidth, false, ImmersiveStyle.Frame);
        }

        // Slot `index`'s item icon centred in its cell and leaned with it; nothing for a slot past the row.
        private void DrawIcon(int index)
        {
            VisorFrameSprite icon = _icons[index];
            if (index >= _model.Count)
            {
                icon.Set(null, 0f, 0f);
                return;
            }

            VisorFrameCell cell = _model.Cell(index);
            float height = VisorFrameLayout.CellHeight * _model.Scale;
            icon.Place(cell.CentreX, (cell.BottomLeftY + cell.BottomRightY) / 2f - height / 2f);
            icon.Set(_sprites[index], VisorFrameLayout.IconBox * height, -cell.Slope);
            TintIcon(index);
        }

        // Slot `index`'s icon at its lit weight's level.
        private void TintIcon(int index) =>
            _icons[index].color = VisorFrameSpriteInk.Tint(VisorSlotFade.IconLevel(_fades.Lit(index)));

        // Slot `index`'s bar or prompt over its cell; none for a slot past the row, without a gauge or without the bar parts.
        private void DrawBar(int index)
        {
            if (_barParts == null)
                return;

            VisorFrameHotbarBar bar = _barViews[index];
            if (!_bars.Shows(_model, index))
            {
                bar?.Hide();
                return;
            }

            if (bar == null)
                bar = _barViews[index] = new VisorFrameHotbarBar(_barRoot, _barParts, Font(), _sheet, _light);
            if (_bars.Kind(index) == VisorHotbarGaugeKind.Pull)
                bar.SetPrompt(_bars, index, _reload);
            else
                bar.SetNumber(_bars, index);
            _bars.Place(_model, index, out VisorHotbarBarPlace place);
            bar.Draw(_bars, index, place, _fades.BarLit(index), _model.Scale);
        }

        // Slot `index`'s spare rounds in its cell's top right corner; none for a slot past the row, without a spare or
        // without the bar parts. The label is made the first time the slot shows one.
        private void DrawSpare(int index)
        {
            if (_barRoot == null)
                return;

            VisorFrameLabel label = _spareLabels[index];
            if (!_bars.PlaceSpare(_model, index, out float right, out float baseline, out float slope))
            {
                label?.Show(false);
                return;
            }

            if (label == null)
            {
                label = _spareLabels[index] = VisorPaint.Label(_barRoot, Font(), new VisorText
                {
                    Text = "Spare",
                    Cap = VisorFrameHotbarBars.NumberCap,
                    Align = VisorAlign.Right,
                    Level = VisorFrameLayout.CellLevel,
                    Colour = ImmersiveStyle.Frame,
                });
                label.UseLight(_light);
            }

            label.SetText(VisorHealthNumber.Text(_bars.Spare(index)));
            label.SetColour(_bars.SpareWarns(index) ? ImmersiveStyle.Warning : ImmersiveStyle.Frame);
            label.SetLevel(_bars.SpareLevel(index, _throwHeld, _fades.Lit(index)));
            label.Place(right, baseline, slope, 0f);
            label.Show(true);
        }

        // HANDS FULL at its baseline and its step down, re-placed only when the step changed.
        private void PlaceHandsFull()
        {
            float shift = _barParts != null ? _bars.HandsShift(_model) : 0f;
            if (shift == _handsShift)
                return;

            _handsShift = shift;
            _handsFull.Place(VisorFrameLayout.CentreX, _model.HandsFullBaseline() + shift, 0f, 0f);
        }

        // Vanilla's battery readout (the lit icon and meter, the unlit gauge behind them) under Core's hide-only claim,
        // each node found again on every refresh, or handed back with the state it had.
        private void HideStockBattery(bool hide)
        {
            if (hide == (_stockBattery != null))
                return;

            if (!hide)
            {
                _stockBattery.Dispose();
                _stockBattery = null;
                return;
            }

            HUDManager hud = HUDManager.Instance;
            if (hud != null)
                _stockBattery = new VisorStockLeaves(hud.transform, VisorBatteryStock.Count, FindStockBattery);
        }

        private static Transform FindStockBattery(Transform root, int node)
        {
            HUDManager hud = HUDManager.Instance;
            if (hud == null)
                return null;
            Transform icon = hud.batteryIcon != null ? hud.batteryIcon.transform : null;
            Transform meter = hud.batteryMeter != null ? hud.batteryMeter.transform : null;
            Transform corner = hud.PlayerInfo != null && hud.PlayerInfo.canvasGroup != null ? hud.PlayerInfo.canvasGroup.transform : null;
            return VisorBatteryStock.Find(node, icon, meter, corner);
        }

        // The row's box (cells, caps, tails, the hands-full text and the bars), frame px: the ink's own while the row has
        // cells and shows, and the light's cover grown by the margin.
        private void ReportBox()
        {
            if (!Built)
            {
                _visorInk?.Clear(this);
                return;
            }

            _model.Bounds(_barParts != null ? _bars : null, 0f, out float left, out float top, out float right, out float bottom);
            bool cells = right > left;
            if (cells && Shows)
                _visorInk?.Report(this, left, top, right, bottom);
            else
                _visorInk?.Clear(this);
            if (cells)
                _light?.Cover(this, left - RegionMargin, top - RegionMargin, right + RegionMargin, bottom + RegionMargin);
        }

        public void UseInk(VisorInk ink)
        {
            if (!ReferenceEquals(ink, _visorInk))
                _visorInk?.Clear(this);
            _visorInk = ink;
            ReportBox();
        }

        // The row hidden or shown again: the cells show their weights' targets at once.
        protected override void ShowsChanged()
        {
            _fades.Snap();
            ReportBox();
        }
    }
}
