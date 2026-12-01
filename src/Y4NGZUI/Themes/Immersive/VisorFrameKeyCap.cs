using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// One bound control's picture on the glass outside the control tips (<see cref="VisorKeyPicture"/>): its quads cut from
    /// the sprite sheet (<see cref="VisorTipSheetGraphic"/>) and its text on a label made the first time its cap height is
    /// needed, measured on a hidden ruler made the same way. Its colour and level are its owner's (<see cref="SetInk"/>);
    /// the pad flag is the control tips' (<see cref="ControlTipBindingGlyphs.UsingController"/>). Its objects go with its
    /// owner's root. After its labels exist it allocates only a new key's text and a cut.
    /// </summary>
    internal sealed class VisorFrameKeyCap
    {
        private const string Ellipsis = "\u2026";

        private readonly VisorKeyPicture _picture = new VisorKeyPicture();
        private readonly Transform _root;
        private readonly TMP_FontAsset _font;
        private readonly VisorTipSheetGraphic _graphic;
        private readonly VisorTextWidth _measure;
        private readonly string _ellipsis;
        private readonly List<VisorFrameLabel> _texts = new List<VisorFrameLabel>(2);
        private readonly List<float> _textCaps = new List<float>(2);
        private readonly List<VisorFrameLabel> _rulers = new List<VisorFrameLabel>(2);
        private readonly List<float> _rulerCaps = new List<float>(2);
        private VisorFrameLabel _text; // the label the shown text is on
        private VisorHudLight _light;
        private Color32 _colour;
        private float _level;
        private bool _drawn;

        /// <param name="root">The owner's root the picture and its text draw under.</param>
        /// <param name="name">The picture's object name.</param>
        /// <param name="font">The frame's font.</param>
        /// <param name="sheet">The sprite sheet, or null: the label alone draws.</param>
        /// <param name="light">The light the root draws under, or null.</param>
        internal VisorFrameKeyCap(Transform root, string name, TMP_FontAsset font, Sprite sheet, VisorHudLight light)
        {
            _root = root;
            _font = font;
            _light = light;
            _colour = ImmersiveStyle.Frame;
            _level = 1f;
            _graphic = VisorTipSheetGraphic.Create(root, name, sheet, VisorFrameSpriteInk.Tint(_colour, _level));
            _graphic.UseLight(light);
            _measure = Measure;
            _ellipsis = font != null && font.HasCharacter('\u2026', true, true) ? Ellipsis : "...";
        }

        /// <summary>A label was given that shows.</summary>
        internal bool Shown => _picture.Shown;

        /// <summary>The picture's cell, which sets how far its ink box reaches above and below its line.</summary>
        internal VisorTipCell Cell => _picture.Cell;

        /// <summary>The ink box's width with the whole text, frame px.</summary>
        internal float Width => _picture.Width;

        /// <summary>The narrowest ink box the text is cut to fit.</summary>
        internal float MinWidth => _picture.MinWidth;

        /// <summary>The bound control's label, null or empty for none; true when the key or its widths changed, so the owner draws it again.</summary>
        internal bool SetLabel(string label) =>
            _picture.SetLabel(label, ControlTipBindingGlyphs.UsingController, _graphic.HasSheet, _measure, _ellipsis);

        /// <summary>
        /// A control tip row's key: its <paramref name="label"/>, control <paramref name="path"/> and pad flag, read as the
        /// control tips read them; true when the key or its widths changed.
        /// </summary>
        internal bool SetLabel(string label, string path, bool pad) =>
            _picture.SetLabel(label, pad, _graphic.HasSheet, _measure, _ellipsis, path);

        /// <summary>The picture's and its text's colour and level, written on change.</summary>
        internal void SetInk(Color32 colour, float level)
        {
            if (colour.r == _colour.r && colour.g == _colour.g && colour.b == _colour.b && level == _level)
                return;

            _colour = colour;
            _level = level;
            _graphic.color = VisorFrameSpriteInk.Tint(colour, level);
            if (_text != null)
                Ink(_text, _picture.Text.Level);
        }

        /// <summary>
        /// Draws the picture with its ink box from <paramref name="left"/>, <paramref name="width"/> wide, on the straight line
        /// through (<paramref name="x0"/>, <paramref name="y0"/>) at <paramref name="slope"/>; called only when its place, width or key changed.
        /// </summary>
        internal void Draw(float left, float width, float x0, float y0, float slope)
        {
            _picture.Lay(left, width, x0, y0, slope, _measure, _ellipsis);
            _graphic.Draw(_picture.QuadCount > 0 ? _picture : null);
            _drawn = true;
            ref readonly VisorTipText text = ref _picture.Text;
            VisorFrameLabel shown = text.Text != null ? TextFor(text.Cap) : null;
            if (_text != null && !ReferenceEquals(_text, shown))
                _text.Show(false);
            _text = shown;
            if (shown == null)
                return;

            shown.SetText(text.Text);
            shown.SetSpacing(text.Spacing);
            Ink(shown, text.Level);
            shown.Place(text.X, text.Y, text.Slope, 0f);
            shown.Show(true);
        }

        /// <summary>Hides the picture and its text.</summary>
        internal void Hide()
        {
            if (!_drawn)
                return;

            _drawn = false;
            _graphic.Draw(null);
            _text?.Show(false);
        }

        internal void UseLight(VisorHudLight light)
        {
            _light = light;
            _graphic.UseLight(light);
            for (int i = 0; i < _texts.Count; i++)
                _texts[i].UseLight(light);
        }

        private void Ink(VisorFrameLabel label, float styleLevel)
        {
            label.SetColour(_colour);
            label.SetLevel(_level * styleLevel);
        }

        // The label for a text of cap `cap`, made the first time.
        private VisorFrameLabel TextFor(float cap)
        {
            int index = _textCaps.IndexOf(cap);
            if (index >= 0)
                return _texts[index];

            VisorFrameLabel label = VisorPaint.Label(_root, _font,
                new VisorText { Text = "KeyText", Cap = cap, Align = VisorAlign.Centre, Level = _level, Colour = _colour });
            label.UseLight(_light);
            _texts.Add(label);
            _textCaps.Add(cap);
            return label;
        }

        private float Measure(string text, in VisorText style)
        {
            int index = _rulerCaps.IndexOf(style.Cap);
            VisorFrameLabel ruler;
            if (index >= 0)
            {
                ruler = _rulers[index];
            }
            else
            {
                ruler = VisorPaint.Label(_root, _font, new VisorText { Text = "KeyRuler", Cap = style.Cap, Align = VisorAlign.Left });
                ruler.Show(false);
                _rulers.Add(ruler);
                _rulerCaps.Add(style.Cap);
            }

            ruler.SetSpacing(style.Spacing);
            ruler.SetText(text);
            return ruler.Measure();
        }
    }
}
