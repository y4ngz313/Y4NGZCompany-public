using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI.Themes.Hairline;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>Draws <see cref="HudSurface.PlanetCard"/> on the Immersive frame: the moon card at the glass's left on landing.</summary>
    [ImmersiveSurface(HudSurface.PlanetCard)]
    internal sealed class VisorFramePlanetCardRenderer : VisorFrameRenderer
    {
        private readonly List<VisorFrameAttachment> _attachments = new List<VisorFrameAttachment>(1);

        internal override bool HasLiveAttachment => VisorFrameAttachment.AnyLive(_attachments);

        public override HudSurfaceAttachment Attach(Transform root) =>
            VisorFrameAttachment.Open(new VisorFramePlanetCardAttachment(), root, _attachments);
    }

    /// <summary>
    /// The frame's moon card (<see cref="IHudPlanetCardView"/>, fed by <c>PlanetCardPresenter</c> from the stock intro card,
    /// which <c>PlanetCardMount</c> parks while a view is bound): every rule lives in <see cref="VisorMoonCardModel"/>, this
    /// draws what it says. The attachment lives as long as the presenter binds it; the card's objects only from the Show
    /// cue to the end of the fade the Hide cue starts. At Show it copies the five authored parts, measures the font's
    /// advance once and prepares every printed prefix, so the step (<see cref="SetLayerAlpha"/>, once a frame) builds no
    /// string: it fades the rim and the wires and turns the globe through their groups and rotation, fills the leader,
    /// writes a label only when its shown count moves, shows the bolt and moves the caret, each written only on a change;
    /// once the print has ended it writes nothing but the group's alpha. The group ignores the HUD root's fade and takes
    /// the stock card layer's alpha instead, times the fade. Three nested canvases (the turning globe, the lines, the
    /// print) keep a step's re-batch to what it changed. A layer rebuilt mid-card builds the card again from the clock.
    /// </summary>
    internal sealed class VisorFramePlanetCardAttachment : VisorFrameAttachment, IHudPlanetCardView, IVisorMoonCardView, IVisorInkUser
    {
        // The leader fills by its uv from the landing mark's end: its arrays go under a fill part's name.
        private const string LeaderFill = ImmersiveThemePackage.MoonCardLeader + "-fill";
        // The font's advance is measured at the number's cap, the largest.
        private const VisorMoonCardPiece RulerPiece = VisorMoonCardPiece.Number;

        private readonly VisorMoonCardModel _model = new VisorMoonCardModel();
        private readonly VisorFrameLabel[] _labels = new VisorFrameLabel[VisorMoonCardModel.PieceCount];
        private readonly string[][] _prefixes = new string[VisorMoonCardModel.PieceCount][]; // per piece, its first k characters at k
        private readonly int[] _shown = new int[VisorMoonCardModel.PieceCount]; // the characters each label shows; -1 writes it again
        private RectTransform _root;
        private VisorHudLight _light;
        private VisorInk _visorInk;
        // The card, from the Show cue to the end of its fade; the hide time NaN until the Hide cue. Seconds of Time.time.
        private bool _showing;
        private float _shownAt;
        private float _hiddenAt = float.NaN;
        // The parts, copied on the card's first build and kept until it ends.
        private VisorMeshPart _globePart;
        private VisorMeshPart _rimPart;
        private VisorMeshGroup _leaderGroup;
        private VisorMeshGroup _boltGroup;
        private VisorMeshGroup _caretGroup;
        private float _boltLevel; // the bolt's and the caret's authored levels
        private float _caretLevel;
        private VisorFrameBounds _caretInk; // part px
        // The objects of the current build; null while there are none.
        private RectTransform _lines;
        private RectTransform _print;
        private VisorFrameGlobeMount _globe;
        private VisorFrameMeshPair _leader;
        private VisorFrameMeshPair _bolt;
        private VisorFrameMeshPair _caret;
        private float _advancePerCap;
        private int _printed;
        private bool _settled; // the print has ended and its last state is drawn
        private readonly VisorTypingTicks _ticks = new VisorTypingTicks(false); // the print's typing ticks

        internal VisorFramePlanetCardAttachment()
            : base("VisorFramePlanetCard")
        {
        }

        // The card's objects are all built: the caret is the last.
        private bool Drawn => Built && _caret != null;

        /// <summary>The moon's name, such as <c>41 Experimentation</c>; the frame prints no caption.</summary>
        public void SetHeader(string label, string name) => Changed(_model.SetHeader(name));

        public void SetSummary(string text) => Changed(_model.SetSummary(text));

        public void SetSecurity(string text) => Changed(_model.SetSecurity(text));

        /// <summary>The hazard grade, such as <c>B</c>; the frame prints its own HAZARD label, not the stock caption.</summary>
        public void SetRisk(string label, string value) => Changed(_model.SetRisk(value));

        /// <summary>
        /// Show starts the card over under the level's weather and returns when its print ends; Hide starts its fade and
        /// returns the fade's length, after which its objects go; any other cue does nothing and returns 0.
        /// </summary>
        public override float Play(HudMotionCue cue)
        {
            switch (cue)
            {
                case HudMotionCue.Show:
                    Show();
                    return _model.PrintEnd;
                case HudMotionCue.Hide:
                    if (!_showing)
                        return 0f;
                    if (float.IsNaN(_hiddenAt))
                        _hiddenAt = Time.time;
                    return VisorMoonCardModel.FadeOutSeconds;
                default:
                    return 0f;
            }
        }

        /// <summary>The stock card layer's alpha once a frame: the card steps here and shows at that alpha times its fade.</summary>
        public void SetLayerAlpha(float alpha)
        {
            VisorHudLight.Follow();
            if (!_showing)
            {
                SetGroupAlpha(0f);
                return;
            }

            float now = Time.time;
            float fade = 1f;
            if (!float.IsNaN(_hiddenAt))
            {
                float since = now - _hiddenAt;
                if (since >= VisorMoonCardModel.FadeOutSeconds)
                {
                    EndCard();
                    SetGroupAlpha(0f);
                    return;
                }

                fade = VisorMoonCardModel.FadeOut(since);
            }

            // A build that stopped partway stays hidden; while the layer is gone the alpha is kept for the next root. The step reads
            // whether the card shows, so the alpha is set first.
            SetGroupAlpha(Built && !Drawn ? 0f : alpha * fade);
            if (!_settled && Drawn)
                Step(now - _shownAt);
        }

        public override void UseLight(VisorHudLight light)
        {
            if (!Built)
            {
                // The objects went with the root; the card's clock, parts and prefixes stay for its next build.
                _light = null;
                _root = null;
                ForgetObjects();
                return;
            }

            _light = light;
            if (Drawn)
                LightCard(light);
        }

        /// <summary><c>PlanetCardMount</c> parks the stock card while a view is bound: the claim hides nothing.</summary>
        protected override HudSurfaceAttachment ClaimStock(Transform stockRoot) => null;

        protected override void Build(RectTransform root)
        {
            _root = root;
            // The HUD root fades during the landing; the card takes the stock card layer's alpha instead.
            Group.ignoreParentGroups = true;
            if (!_showing)
            {
                SetGroupAlpha(0f);
                return;
            }

            BuildCard();
        }

        // The level's weather, read as the loading cover reads it, into the model and the clock started; the card's objects
        // built again from the start.
        private void Show()
        {
            StartOfRound round = StartOfRound.Instance;
            SelectableLevel level = round != null ? round.currentLevel : null;
            _model.SetWeather(level != null ? LoadingScreenPresenter.WeatherWords(level.currentWeather) : string.Empty);
            DropObjects();
            _showing = true;
            _ticks.Reset();
            _shownAt = Time.time;
            _hiddenAt = float.NaN;
            if (Built)
                BuildCard();
        }

        // A drawn text, place, level or colour changed: a drawn card prepares its prefixes again and lays its labels out.
        private void Changed(bool changed)
        {
            if (!changed || !Drawn)
                return;
            Prepare();
            Lay();
        }

        // The card's objects under the root, drawn at the clock's present: the lines' canvas (the leader's and the bolt's
        // edges and halos, the globe with its rim, then their inks) and the print's (a label per piece, then the caret).
        private void BuildCard()
        {
            RectTransform plane = ImmersiveFrame.Plane;
            if (plane == null || (_globePart == null && !CopyParts()))
                return;

            TMP_FontAsset font = Font();
            _model.SetEllipsis(font != null && font.HasCharacter('\u2026', true, true) ? "\u2026" : "...");
            _lines = HairlineChrome.CreateRect(_root, "Lines");
            _lines.gameObject.AddComponent<Canvas>();
            _leader = VisorFrameMeshPair.Create(_lines, "Leader", _leaderGroup);
            _bolt = VisorFrameMeshPair.Create(_lines, "Bolt", _boltGroup);
            _globe = VisorFrameGlobeMount.Create(_lines, _globePart, _rimPart, plane.localScale);
            // Each pair is its edge and halo, then its ink: the inks move after every edge, halo and the globe.
            _leader.Light.transform.SetAsLastSibling();
            _bolt.Light.transform.SetAsLastSibling();

            _print = HairlineChrome.CreateRect(_root, "Print");
            _print.gameObject.AddComponent<Canvas>();
            _advancePerCap = MeasureAdvance(font);
            _model.SetAdvance(_advancePerCap);
            for (int i = 0; i < _labels.Length; i++)
            {
                var piece = (VisorMoonCardPiece)i;
                _labels[i] = new VisorFrameLabel(_print, piece.ToString(), font, VisorMoonCardModel.Cap(piece), _model.Level(piece),
                    TextAlignmentOptions.BaselineLeft, Colour(piece));
                _labels[i].SetSpacing(VisorMoonCardModel.Spacing(piece));
            }

            _caret = VisorFrameMeshPair.Create(_print, "Caret", _caretGroup);
            // The ellipsis and the advance may have cut the name or the conditions again.
            Prepare();
            Lay();
            if (_light != null)
                LightCard(_light);
            _ticks.Follow(_model.Printed(Time.time - _shownAt));
            Step(Time.time - _shownAt);
            ReportBox();
        }

        // Copies the card's five parts out of the bundle; false, and nothing kept, while one is missing.
        private bool CopyParts()
        {
            VisorMeshPart globe = ImmersiveThemePackage.Part(ImmersiveThemePackage.MoonCardGlobe);
            VisorMeshPart rim = ImmersiveThemePackage.Part(ImmersiveThemePackage.MoonCardRim);
            VisorMeshPart leader = ImmersiveThemePackage.Part(ImmersiveThemePackage.MoonCardLeader);
            VisorMeshPart bolt = ImmersiveThemePackage.Part(ImmersiveThemePackage.MoonCardBolt);
            VisorMeshPart caret = ImmersiveThemePackage.Part(ImmersiveThemePackage.MoonCardCaret);
            if (globe == null || rim == null || leader == null || bolt == null || caret == null)
                return false;

            _globePart = globe;
            _rimPart = rim;
            _leaderGroup = new VisorMeshGroup(new VisorMeshPart(LeaderFill, leader.Positions, leader.Colours, leader.Channel1, leader.Triangles));
            _boltGroup = new VisorMeshGroup(bolt);
            _caretGroup = new VisorMeshGroup(caret);
            _boltLevel = bolt.Level;
            _caretLevel = caret.Level;
            _caretInk = VisorFrameBounds.Of(caret, VisorMeshPart.InkBand);
            return true;
        }

        private float MeasureAdvance(TMP_FontAsset font) =>
            VisorFontRuler.AdvancePerCap(_print, font, VisorMoonCardModel.Cap(RulerPiece), ImmersiveStyle.DefaultAdvancePerCap);

        // Each piece's prefixes, made again only for a piece whose text changed.
        private void Prepare()
        {
            for (int i = 0; i < _prefixes.Length; i++)
            {
                string text = _model.Text((VisorMoonCardPiece)i);
                string[] prefixes = _prefixes[i];
                if (prefixes != null && string.Equals(prefixes[prefixes.Length - 1], text, StringComparison.Ordinal))
                    continue;
                prefixes = new string[text.Length + 1];
                for (int k = 0; k < prefixes.Length; k++)
                    prefixes[k] = text.Substring(0, k);
                _prefixes[i] = prefixes;
            }
        }

        // Every label at its piece's place (its row's, which moves with the printed rows), colour and level; every printed value is written again on the next step.
        private void Lay()
        {
            for (int i = 0; i < _labels.Length; i++)
            {
                var piece = (VisorMoonCardPiece)i;
                float x = _model.X(piece, _advancePerCap);
                VisorFrameLabel label = _labels[i];
                label.Place(x, _model.BaselineY(piece, x), _model.Slope(piece), 0f);
                label.SetColour(Colour(piece));
                label.SetLevel(_model.Level(piece));
                _shown[i] = -1;
            }

            _printed = -1;
            _settled = false;
        }

        // The card t seconds after Show: the labels and the bolt only when the printed count moved. Every motion ends by
        // the print's end, so the card is settled from there until its content changes.
        private void Step(float t)
        {
            _globe.SetRimLevel(VisorMoonCardModel.RimLevel(t));
            _globe.SetWireLevel(VisorMoonCardModel.WireLevel(t));
            _globe.Turn(VisorMoonCardModel.TurnDegrees(t));
            _leader.SetValue(VisorMoonCardModel.LeaderValue(t));
            int printed = _model.Printed(t);
            // The card shows through the landing's HUD hide (its layer reads IsVisibleIgnoringShipTransit), so its ticks do too.
            if (t < _model.PrintEnd)
                _ticks.Step(HudThemeAudio.Out, Time.unscaledTime, printed,
                    VisorTypingTicks.Heard(Shows, GameplayUiVisibility.IsVisibleIgnoringShipTransit, HudDropoutCues.Silent));
            else
                _ticks.Follow(printed);
            if (printed != _printed)
            {
                _printed = printed;
                for (int i = 0; i < _labels.Length; i++)
                    ShowPrefix(i, _model.Shown((VisorMoonCardPiece)i, printed));
                SetPairLevel(_bolt, _model.BoltShown(printed) ? _boltLevel : 0f);
            }

            bool caret = _model.Caret(t, _advancePerCap, out float x, out float y, out float heightScale);
            if (caret)
            {
                // The ink's top moves to heightScale times its height above the baseline, its edge and halo keeping their widths.
                Redraw(_caret, _caret.Group.Reshape(0, 0f, (heightScale - 1f) * (_caretInk.Top - _caretInk.Bottom), VisorMeshAxis.Y,
                    _caretInk.Top, _caretInk.Bottom));
                _caret.Place(x, y, 0f);
            }

            SetPairLevel(_caret, caret ? _caretLevel : 0f);
            _settled = t >= _model.PrintEnd;
        }

        // A label's first count characters, hidden at none; written when the count moved.
        private void ShowPrefix(int piece, int count)
        {
            if (count == _shown[piece])
                return;
            _shown[piece] = count;
            VisorFrameLabel label = _labels[piece];
            if (count > 0)
                label.SetText(_prefixes[piece][count]);
            label.Show(count > 0);
        }

        private void LightCard(VisorHudLight light)
        {
            for (int i = 0; i < _labels.Length; i++)
                _labels[i].UseLight(light);
            _globe.UseLight(light);
            _leader.UseLight(light);
            _bolt.UseLight(light);
            _caret.UseLight(light);
            if (light != null)
                light.Cover(this, VisorMoonCardModel.CoverLeft, VisorMoonCardModel.CoverTop, VisorMoonCardModel.CoverRight,
                    VisorMoonCardModel.CoverBottom);
        }

        // The card's cover box, the light's own constants without a margin, while its objects are built and it shows.
        private void ReportBox()
        {
            if (_visorInk == null)
                return;

            if (Drawn && Shows)
                _visorInk.Report(this, VisorMoonCardModel.CoverLeft, VisorMoonCardModel.CoverTop, VisorMoonCardModel.CoverRight,
                    VisorMoonCardModel.CoverBottom);
            else
                _visorInk.Clear(this);
        }

        public void UseInk(VisorInk ink)
        {
            if (!ReferenceEquals(ink, _visorInk))
                _visorInk?.Clear(this);
            _visorInk = ink;
            ReportBox();
        }

        protected override void ShowsChanged() => ReportBox();

        // The fade ended: the card's objects, parts and prefixes go, and the clock stops.
        private void EndCard()
        {
            DropObjects();
            _showing = false;
            _hiddenAt = float.NaN;
            _globePart = _rimPart = null;
            _leaderGroup = _boltGroup = _caretGroup = null;
            Array.Clear(_prefixes, 0, _prefixes.Length);
        }

        // Destroys the card's objects in this call, as the root's drop does, also those of a build that stopped partway
        // (the lines' canvas is made first), and empties the light's cover.
        private void DropObjects()
        {
            if (_lines == null)
                return;
            UnityEngine.Object.DestroyImmediate(_lines.gameObject);
            if (_print != null)
                UnityEngine.Object.DestroyImmediate(_print.gameObject);
            if (_light != null)
                _light.Cover(this, 0f, 0f, 0f, 0f);
            ForgetObjects();
            ReportBox();
        }

        private void ForgetObjects()
        {
            _lines = _print = null;
            _globe = null;
            _leader = _bolt = _caret = null;
            Array.Clear(_labels, 0, _labels.Length);
        }

        private Color32 Colour(VisorMoonCardPiece piece) => _model.Warning(piece) ? ImmersiveStyle.Warning : ImmersiveStyle.Frame;

        // Each group holds one part: it draws at level, 0 hiding it.
        private static void SetPairLevel(VisorFrameMeshPair pair, float level) => Redraw(pair, pair.Group.SetLevel(0, level));

        // A changed group redraws both of its graphics.
        private static void Redraw(VisorFrameMeshPair pair, bool changed)
        {
            if (!changed)
                return;

            pair.Under.SetVerticesDirty();
            pair.Light.SetVerticesDirty();
        }
    }
}
