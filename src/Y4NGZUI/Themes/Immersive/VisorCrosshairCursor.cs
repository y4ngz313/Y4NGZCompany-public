using System;
using TMPro;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI.Themes.Hairline;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The interaction cursor on the Immersive frame, beside the visor's reticle: the ring, the hold's unlit track and lit
    /// arc (<see cref="VisorCrosshairModel.Cursor"/>), and the tip row, the cursor row's label as the control tips write a
    /// label (<see cref="VisorTipColumn"/>), left-aligned, then its key cap (<see cref="VisorFrameKeyCap"/>), centred on the
    /// aim line past the outermost mark. It draws on <see cref="ImmersiveFrame.Under"/> under a group of its own that
    /// ignores the HUD root's fade and takes the ControlTips prefab layer's alpha
    /// (<see cref="Y4ngzPromptOverlay.TipsLayerAlpha"/>), the layer Hairline's cursor draws in: the gameplay gate hides it,
    /// the turret focus does not dim it, and neither HUD opacity nor the Idle Fade touches it. Its owner,
    /// <see cref="VisorFrameControlTipsAttachment"/>, builds it with its own objects and drops it with them. The strokes
    /// and the tip row are laid again only when the cursor state, the hold, the picture, the reticle's rest reach or the
    /// tip row changed; the rest weapon radius counts only while the hold shows and the reach only while the tip row is
    /// drawn. With the HUD light the ink and texts take its stencil-writing materials and the drawn marks have one region
    /// under the glass while the group shows (<see cref="VisorUnderLight"/>).
    /// </summary>
    internal sealed class VisorCrosshairCursor : IVisorHudLightOwner
    {
        private readonly VisorCrosshairReach _reach;
        private readonly VisorFrameStrokes _strokes = new VisorFrameStrokes();
        private readonly VisorTipColumn _tip = new VisorTipColumn();
        private readonly VisorUnderLight _cover;
        private RectTransform _root; // null while the objects do not exist
        private float _alpha; // the layer's alpha the group takes, 0..1
        private CanvasGroup _group;
        private VisorFrameInk _glow;
        private VisorFrameInk _ink;
        private VisorFrameLabel _label;
        private VisorFrameKeyCap _key;
        private VisorHudLight _light;
        private Camera _ui;
        private PromptCursorState _cursor;
        private float _hold;
        private string _token; // the tip row's key, null without a tip row or the sheet
        private string _path; // the tip row's control path
        private bool _pad; // the tip row is read for a controller
        private bool _drawn; // the strokes and the tip row hold the inputs below
        private PromptCursorState _drawnCursor;
        private float _drawnHold;
        private float _drawnWeapon;
        private float _drawnReach;
        private int _drawnTip;
        private VisorPictureView _drawnView;
        private bool _boxed; // the drawn marks' ink box below holds
        private float _left, _top, _right, _bottom;
        private bool _keyLaid; // the key cap is drawn at the place below
        private float _keyLeft;
        private float _keyLine;

        internal VisorCrosshairCursor(VisorCrosshairReach reach)
        {
            _reach = reach;
            _cover = new VisorUnderLight(this);
        }

        /// <summary>Builds the objects on Under in <paramref name="font"/>, the key cap from <paramref name="sheet"/> (null: its text alone); nothing without Under.</summary>
        internal void Build(TMP_FontAsset font, Sprite sheet)
        {
            RectTransform under = ImmersiveFrame.Under;
            if (under == null)
                return;

            _root = HairlineChrome.CreateRect(under, "VisorCursor");
            _group = _root.gameObject.AddComponent<CanvasGroup>();
            _group.ignoreParentGroups = true;
            _group.interactable = false;
            _group.blocksRaycasts = false;
            _group.alpha = 0f;
            _alpha = 0f;
            _glow = VisorFrameInk.Create(_root, "CursorGlow", _strokes, true);
            _ink = VisorFrameInk.Create(_root, "CursorInk", _strokes, false);
            VisorText label = VisorCrosshairTable.TipLabel;
            label.Text = "CursorTip";
            label.Colour = ImmersiveStyle.Frame;
            _label = VisorPaint.Label(_root, font, label);
            _label.Show(false);
            _key = new VisorFrameKeyCap(_root, "CursorKey", font, sheet, _light);
            _ink.material = _light != null ? _light.GraphicMaterial : null;
            _label.UseLight(_light);
            _tip.Reset();
            _drawn = false;
            _keyLaid = false;
        }

        /// <summary>The cursor's state and hold fill from the prompt overlay's replay.</summary>
        internal void Set(PromptCursorState cursor, float hold)
        {
            _cursor = cursor;
            _hold = hold;
        }

        /// <summary>
        /// The tip row: while <paramref name="shown"/>, <paramref name="rows"/>[0] laid out as the control tips lay a row
        /// out (<see cref="VisorTipColumn.Set"/>, measured with <paramref name="measure"/>), else none.
        /// </summary>
        internal void SetTip(ControlTipRow[] rows, bool shown, VisorTextWidth measure, string ellipsis, bool sheet)
        {
            _tip.Set(rows, 0, shown ? 1 : 0, measure, ellipsis, sheet);
            _token = shown && sheet ? rows[0].Token : null;
            _path = shown ? rows[0].Path : null;
            _pad = shown && rows[0].Pad;
        }

        /// <summary>
        /// The frame's step: the group's alpha, then the marks laid again when an input changed, and the light's region over
        /// them; everything hidden without a picture to centre on.
        /// </summary>
        internal void Draw()
        {
            if (_root == null)
                return;

            WriteAlpha(Y4ngzPromptOverlay.TipsLayerAlpha());
            _ui = VisorUnderProjection.UiCamera();
            if (!VisorUnderProjection.View(_ui, out VisorPictureView view))
            {
                Hide();
                return;
            }

            // The weapon radius sets the hold radius and the reach sets the tip row's x: each counts only while it is drawn.
            float weapon = _hold > 0f ? _reach.WeaponRadius : 0f;
            float reach = _tip.Count > 0 ? _reach.Reach : 0f;
            if (!_drawn || _cursor != _drawnCursor || _hold != _drawnHold || weapon != _drawnWeapon || reach != _drawnReach
                || _tip.Version != _drawnTip || view.CentreX != _drawnView.CentreX || view.CentreY != _drawnView.CentreY
                || view.GainX != _drawnView.GainX || view.GainY != _drawnView.GainY)
            {
                _drawn = true;
                _drawnCursor = _cursor;
                _drawnHold = _hold;
                _drawnWeapon = weapon;
                _drawnReach = reach;
                _drawnTip = _tip.Version;
                _drawnView = view;
                VisorCrosshairModel.Cursor(_strokes, in view, _cursor, _hold, weapon, reach, out float tipX, out float aimY);
                _glow.SetVerticesDirty();
                _ink.SetVerticesDirty();
                _boxed = VisorCrosshairModel.InkBox(_strokes, out _left, out _top, out _right, out _bottom);
                LayTip(in view, tipX, aimY);
            }

            Light();
        }

        /// <summary>The alpha the cursor's ink shows at: its group's; 0 without objects.</summary>
        public float LightAlpha => _group != null ? _group.alpha : 0f;

        internal void UseLight(VisorHudLight light)
        {
            _light = light;
            _cover.Use(light);
            if (_root == null)
                return;

            _ink.material = light != null ? light.GraphicMaterial : null;
            _label.UseLight(light);
            _key.UseLight(light);
            Light();
        }

        /// <summary>The light's region taken away and the objects destroyed now, unless Unity already did.</summary>
        internal void Drop()
        {
            _cover.Clear();
            _drawn = false;
            _boxed = false;
            _strokes.Clear();
            if (_root != null)
                UnityEngine.Object.DestroyImmediate(_root.gameObject);
            _root = null;
            _group = null;
            _glow = null;
            _ink = null;
            _label = null;
            _key = null;
        }

        // The label at the row's start with its caps centred on the aim line, then the key cap with its ink box centred on
        // it; each grows the ink box the light covers.
        private void LayTip(in VisorPictureView view, float tipX, float aimY)
        {
            if (_tip.Count == 0)
            {
                _label.Show(false);
                HideKey();
                return;
            }

            ref readonly VisorTipRow row = ref _tip.Row(0);
            float width = row.Label.Text.Length > 0 ? row.LabelWidth : 0f;
            if (width > 0f)
            {
                float baseline = VisorCrosshairModel.TipBaseline(aimY);
                _label.SetText(row.Label.Text);
                _label.SetLevel(VisorCrosshairModel.TipLabelLevel(_cursor));
                _label.Place(tipX, baseline, 0f, 0f);
                _label.Show(true);
                Grow(tipX, baseline - VisorCrosshairTable.TipLabel.Cap, tipX + width, baseline);
            }
            else
            {
                _label.Show(false);
            }

            bool keyChanged = _key.SetLabel(row.HasPicture ? _token : null, _path, _pad);
            if (!row.HasPicture || !_key.Shown)
            {
                HideKey();
                return;
            }

            bool pill = _key.Cell == VisorTipCell.Pill;
            float left = VisorCrosshairModel.TipKeyLeft(in view, tipX, width);
            float line = VisorCrosshairModel.TipKeyLine(aimY, pill);
            _key.SetInk(ImmersiveStyle.Frame, VisorCrosshairModel.TipKeyLevel(_cursor));
            if (keyChanged || !_keyLaid || left != _keyLeft || line != _keyLine)
            {
                _keyLaid = true;
                _keyLeft = left;
                _keyLine = line;
                _key.Draw(left, _key.Width, left, line, 0f);
            }

            float above = (pill ? VisorTipsTable.PillAbove : VisorTipsTable.CapAbove) * VisorFrameHotbarBars.DesignDown;
            float below = (pill ? VisorTipsTable.PillBelow : VisorTipsTable.CapBelow) * VisorFrameHotbarBars.DesignDown;
            Grow(left, line - above, left + _key.Width, line + below);
        }

        private void HideKey()
        {
            _key.Hide();
            _keyLaid = false;
        }

        private void Grow(float left, float top, float right, float bottom)
        {
            if (!_boxed)
            {
                _boxed = true;
                _left = left;
                _top = top;
                _right = right;
                _bottom = bottom;
                return;
            }

            _left = Math.Min(_left, left);
            _top = Math.Min(_top, top);
            _right = Math.Max(_right, right);
            _bottom = Math.Max(_bottom, bottom);
        }

        // Nothing shows: the strokes cleared, the tip row hidden and the light's region gone.
        private void Hide()
        {
            _cover.Clear();
            if (!_drawn)
                return;

            _drawn = false;
            _boxed = false;
            _strokes.Clear();
            _glow.SetVerticesDirty();
            _ink.SetVerticesDirty();
            _label.Show(false);
            HideKey();
        }

        // The drawn marks' region while the group shows; none while nothing is drawn or the group's alpha is 0.
        private void Light()
        {
            if (_drawn && _boxed && _alpha > 0f)
                _cover.Cover(_ui, _left, _top, _right, _bottom);
            else
                _cover.Clear();
        }

        // The layer's alpha on the group, written on change and never while a holder suppresses the group.
        private void WriteAlpha(float layer)
        {
            float alpha = !(layer > 0f) ? 0f : layer > 1f ? 1f : layer;
            _alpha = alpha;
            if (_group.alpha != alpha && !HudSuppressionRegistry.IsSuppressed(_group))
                _group.alpha = alpha;
        }
    }
}
