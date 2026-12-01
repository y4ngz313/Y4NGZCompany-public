using System.Collections.Generic;
using TMPro;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The boot line on the glass (<see cref="IVisorBootLineView"/>, driven by <see cref="ImmersiveBootLinePresenter"/>): the
    /// plugin's name and version as two labels, and the print caret, every rule in <see cref="VisorBootLineModel"/>. It is
    /// not a surface of the frame: it holds nothing of the stock <c>SystemsOnline</c> (the presenter hides the stock text and
    /// its frame), lives from <see cref="Open(Transform)"/> to <see cref="VisorFrameAttachment.Dispose"/> and fades with the HUD root's
    /// group, so Hide HUD and the pause menu hide it. A step writes a label only when its shown count moves, moves the caret
    /// only when it moved and writes the group's alpha on change; a held line, its print done and its fade not begun, writes
    /// nothing. A layer rebuilt mid-print draws the line again at the last step's time. <see cref="Hide"/> writes the alpha
    /// alone, so it is safe inside the stock object's <c>OnEnable</c> and <c>OnDisable</c>, where Unity refuses the dispose's
    /// <c>DestroyImmediate</c>.
    /// </summary>
    internal sealed class VisorFrameBootLine : VisorFrameAttachment, IVisorBootLineView
    {
        private const float CoverMargin = 8f;

        private static readonly List<VisorFrameAttachment> Views = new List<VisorFrameAttachment>(1);

        // The caret's authored part as a group, widened once: its ink is Factor times as wide as authored at the line's cap.
        private readonly VisorMeshGroup _caretGroup;
        private readonly float _caretLevel;
        private readonly VisorFrameBounds _caretInk; // part px
        private VisorBootLineModel _model;
        private float _t;
        // The objects of the current build; null while there are none.
        private RectTransform _root;
        private VisorFrameLabel _nameLabel;
        private VisorFrameLabel _versionLabel;
        private VisorFrameMeshPair _caret;
        private VisorHudLight _light;
        private VisorFrameBounds _cover; // frame px
        private int _nameShown; // the characters each label shows; -1 writes it again
        private int _versionShown;
        private bool _laid; // the labels stand at the model's places and the cover is set

        private VisorFrameBootLine(VisorMeshPart caret)
            : base("VisorFrameBootLine")
        {
            _caretGroup = new VisorMeshGroup(caret);
            _caretLevel = caret.Level;
            _caretInk = VisorFrameBounds.Of(caret, VisorMeshPart.InkBand);
            _caretGroup.Reshape(0, 0f, (_caretInk.Right - _caretInk.Left) * VisorBootLineModel.CaretWiden);
        }

        /// <summary>
        /// The line on the glass over the stock object <paramref name="stockRoot"/>; null, and nothing built, without the
        /// caret part or a glass plane.
        /// </summary>
        internal static IVisorBootLineView Open(Transform stockRoot)
        {
            VisorMeshPart caret = ImmersiveThemePackage.Part(ImmersiveThemePackage.MoonCardCaret);
            return caret == null ? null : VisorFrameAttachment.Open(new VisorFrameBootLine(caret), stockRoot, Views) as IVisorBootLineView;
        }

        /// <summary>Draws <paramref name="model"/> <paramref name="t"/> seconds after the stock object turned on.</summary>
        public void Step(VisorBootLineModel model, float t)
        {
            if (!ReferenceEquals(_model, model))
            {
                _model = model;
                _laid = false;
            }

            _t = t;
            // While the layer is gone the alpha is kept for the next root.
            SetGroupAlpha(VisorBootLineModel.Level(t));
            if (!Built || _caret == null)
                return;

            if (!_laid)
                Lay();
            Draw(t);
        }

        /// <summary>Draws nothing until the dispose: the group's alpha goes to 0, and a layer rebuilt meanwhile builds at 0.</summary>
        public void Hide() => SetGroupAlpha(0f);

        public override void UseLight(VisorHudLight light)
        {
            _light = light;
            if (!Built)
            {
                // The objects went with the root; the model and the clock stay for the next build.
                _nameLabel = _versionLabel = null;
                _caret = null;
                _laid = false;
                return;
            }

            if (_caret == null)
                return;

            _nameLabel.UseLight(light);
            _versionLabel.UseLight(light);
            _caret.UseLight(light);
            CoverLight();
        }

        /// <summary>The presenter holds the stock text and its frame: the claim holds nothing.</summary>
        protected override HudSurfaceAttachment ClaimStock(Transform stockRoot) => null;

        protected override void Build(RectTransform root)
        {
            _root = root;
            TMP_FontAsset font = Font();
            _nameLabel = Label(root, "Name", font, VisorStartupTable.FirstLevel);
            _versionLabel = Label(root, "Version", font, VisorStartupTable.SecondLevel);
            _caret = VisorFrameMeshPair.Create(root, "Caret", _caretGroup);
            SetPairLevel(_caret, 0f);
            _nameShown = _versionShown = -1;
            _laid = false;
            if (_model == null)
                return;

            Lay();
            Draw(_t);
        }

        // Both labels at their places on the model's baseline, which the measured advance fixes, and the light's cover.
        private void Lay()
        {
            VisorBootLineModel model = _model;
            model.SetAdvance(VisorFontRuler.AdvancePerCap(_root, Font(), VisorStartupTable.FirstCap, ImmersiveStyle.DefaultAdvancePerCap));
            PlaceLabel(_nameLabel, model, model.NameX);
            PlaceLabel(_versionLabel, model, model.VersionX);
            _nameShown = _versionShown = -1;
            float highest = Mathf.Min(model.MidY, Mathf.Min(model.BaselineY(model.Left), model.BaselineY(model.Right)));
            float lowest = Mathf.Max(model.MidY, Mathf.Max(model.BaselineY(model.Left), model.BaselineY(model.Right)));
            _cover = new VisorFrameBounds(model.Left - CoverMargin, highest - VisorStartupTable.FirstCap - CoverMargin,
                model.Right + VisorMoonCardModel.CaretGap * VisorStartupTable.Factor + VisorBootLineModel.CaretReach + CoverMargin,
                lowest + CoverMargin);
            _laid = true;
            CoverLight();
        }

        // The labels and the caret at time t: a label's text only when its count moved, the caret's place only when it moved.
        private void Draw(float t)
        {
            VisorBootLineModel model = _model;
            int names = model.NameCount(t);
            if (names != _nameShown)
            {
                _nameShown = names;
                if (names > 0)
                    _nameLabel.SetText(model.NamePrefix(names));
                _nameLabel.Show(names > 0);
            }

            int versions = model.VersionCount(t);
            if (versions != _versionShown)
            {
                _versionShown = versions;
                if (versions > 0)
                    _versionLabel.SetText(model.VersionPrefix(versions));
                _versionLabel.Show(versions > 0);
            }

            bool caret = model.Caret(t, out float x, out float y, out float shear);
            if (caret)
            {
                // The ink's left edge at x and its bottom at y on the sheared baseline, whatever the part's own origin.
                const float scale = VisorBootLineModel.CaretScale;
                _caret.Place(x - scale * _caretInk.Left, y - scale * (_caretInk.Bottom + shear * _caretInk.Left), shear, scale);
            }

            SetPairLevel(_caret, caret ? _caretLevel : 0f);
        }

        private void CoverLight()
        {
            if (_light != null && Built && _laid)
                _light.Cover(this, _cover.Left, _cover.Top, _cover.Right, _cover.Bottom);
        }

        private static void PlaceLabel(VisorFrameLabel label, VisorBootLineModel model, float x) =>
            label.Place(x, model.MidY, model.Slope, model.MidX - x, model.Bend);

        private static VisorFrameLabel Label(RectTransform root, string name, TMP_FontAsset font, float level)
        {
            var label = new VisorFrameLabel(root, name, font, VisorStartupTable.FirstCap, level, TextAlignmentOptions.BaselineLeft,
                ImmersiveStyle.Frame, true);
            label.SetSpacing(VisorStartupTable.FirstSpacing);
            label.Show(false);
            return label;
        }

        // The group holds one part: it draws at level, 0 hiding it; a changed group redraws both of its graphics.
        private static void SetPairLevel(VisorFrameMeshPair pair, float level)
        {
            if (!pair.Group.SetLevel(0, level))
                return;
            pair.Under.SetVerticesDirty();
            pair.Light.SetVerticesDirty();
        }
    }
}
