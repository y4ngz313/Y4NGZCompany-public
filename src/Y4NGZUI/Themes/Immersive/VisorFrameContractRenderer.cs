using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI.Themes.Hairline;
using Y4NGZUI.Themes.Shared;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>Draws <see cref="HudSurface.ContractCard"/> on the Immersive frame: the contract card at the glass's top right.</summary>
    [ImmersiveSurface(HudSurface.ContractCard)]
    internal sealed class VisorFrameContractRenderer : VisorFrameRenderer
    {
        private readonly List<VisorFrameAttachment> _attachments = new List<VisorFrameAttachment>(1);

        internal override bool HasLiveAttachment => VisorFrameAttachment.AnyLive(_attachments);

        public override HudSurfaceAttachment Attach(Transform root) =>
            VisorFrameAttachment.Open(new VisorFrameContractAttachment(), root, _attachments);
    }

    /// <summary>
    /// The frame's contract card, the checklist on a spine, read from Contracted's <see cref="IHudContractCardSource"/>
    /// on every bind, refresh and change: every rule lives in <see cref="VisorContractCardModel"/>, this draws what it says. The line
    /// (filled along its uv), its two ticks, a row's box (open, done or failed) and the title's and the lines' carets are the bundle's
    /// parts, copied on the first build that finds them all and kept for the attachment's life; the spine and the fault and belt
    /// lines' branches are strokes; the title, timer and lines are top-line labels leaning with the line, each with its glow band.
    /// The parts, strokes and bands draw the top line's glow at the light's (<see cref="VisorHudLight.Glow"/>) and the card takes
    /// the top line's scan look. The Intro cue prints
    /// the card from its own clock, a label written only when its printed count moves, until the print settles; content that arrives
    /// without one shows whole, and at rest a change writes only the fields it changed. No cue hides the card: it holds until its
    /// state is empty, and a fading hide fades it through the card root's groups. The stock card's visuals and the stock belt's
    /// leaves stay hidden through named-node claims (the belt's text prints on the card), so the card root keeps Contracted's mode
    /// fade and the belt root its motion; the group's alpha is the card's fade (0 while the card root is not shown, else its mode
    /// group times the contract HUD's group), read once a frame by the root's driver, which also steps a running print. One nested
    /// canvas holds the card, so a step or a timer tick re-batches only the card.
    /// </summary>
    internal sealed class VisorFrameContractAttachment : VisorFrameAttachment, IVisorInkUser
    {
        // The line fills by its uv from its left end: its arrays go under a fill part's name.
        private const string LineFill = ImmersiveThemePackage.ContractLine + "-fill";
        // The printed texts: the title, then each line's.
        private const int TitleText = 0;
        private const int PrintedTexts = 1 + VisorContractCardModel.Lines;
        // The lines that carry a box (the rows and the side row); a box's group holds the open, the done and the failed box.
        private const int Boxes = VisorContractCardModel.SideLine + 1;
        private const int OpenBox = 0;
        private const int DoneBox = 1;
        private const int FailedBox = 2;

        private readonly VisorContractCardModel _model = new VisorContractCardModel();
        private readonly Action _onChanged;
        private readonly VisorFrameLabel[] _texts = new VisorFrameLabel[PrintedTexts];
        private readonly int[] _shown = new int[PrintedTexts]; // the characters each label shows; -1 writes it again
        private readonly VisorTypingTicks _ticks = new VisorTypingTicks(true); // the print's typing ticks
        private readonly VisorMeshGroup[] _boxGroups = new VisorMeshGroup[Boxes];
        private readonly VisorFrameMeshPair[] _boxes = new VisorFrameMeshPair[Boxes];
        private readonly VisorFrameStrokes _spine = new VisorFrameStrokes();
        private readonly VisorFrameStrokes _bands = new VisorFrameStrokes(); // the texts' glow bands
        private IHudContractCardSource _source;
        private bool _released;
        private Transform _card;
        private CanvasGroup _modeGroup;
        private CanvasGroup _hudGroup;
        private bool _fontHasEllipsis;
        private bool _timerShown;
        private bool _bandsDirty;
        private float _introAt; // Time.unscaledTime at the last Intro cue
        private int _spineMarks = -1; // the lines whose mark the spine was last drawn to, a bit each; -1 draws it again
        // The parts as groups, copied on the first build that finds them all and kept for the attachment's life.
        private VisorMeshGroup _lineGroup;
        private VisorMeshGroup _startGroup;
        private VisorMeshGroup _endGroup;
        private VisorMeshGroup _titleCaretGroup;
        private VisorMeshGroup _lineCaretGroup;
        // The objects of the current build; null while there are none.
        private VisorFrameMeshPair _line;
        private VisorFrameMeshPair _start;
        private VisorFrameMeshPair _end;
        private VisorFrameMeshPair _titleCaret;
        private VisorFrameMeshPair _lineCaret;
        private VisorFrameInk _spineGlow;
        private VisorFrameInk _bandGlow;
        private VisorFrameInk _spineInk;
        private VisorFrameLabel _timer;
        private VisorInk _visorInk;

        internal VisorFrameContractAttachment()
            : base("VisorFrameContract")
        {
            _onChanged = OnSourceChanged;
        }

        // The objects exist: built, with every part found.
        private bool Drawn => Built && _timer != null;

        /// <summary>
        /// Follows <paramref name="source"/> when it is a card source (anything else reads as none) and shows its card
        /// whole, with no print, when it has content.
        /// </summary>
        public override void BindSource(IHudSurfaceSource source)
        {
            if (_released)
                return;

            var next = source as IHudContractCardSource;
            if (!ReferenceEquals(next, _source))
            {
                if (_source != null)
                    _source.Changed -= _onChanged;
                _source = next;
                if (_source != null)
                    _source.Changed += _onChanged;
            }

            VisorContractFields changed = Read();
            _model.Bind();
            Take(changed);
        }

        /// <summary>Claims the stock card's rebuilt nodes again and reads the card.</summary>
        public override void Refresh()
        {
            base.Refresh();
            OnSourceChanged();
        }

        /// <summary>
        /// Intro prints the card from the start; every other cue, Hide included, leaves it as it is: a fading hide fades
        /// it through the card root's groups and a running print finishes. Returns 0, so Contracted keeps its own arrival
        /// timing; the stock border flash that a longer intro would skip plays on the hidden border.
        /// </summary>
        public override float Play(HudMotionCue cue)
        {
            if (cue != HudMotionCue.Intro)
                return 0f;

            _model.Intro();
            _introAt = Time.unscaledTime;
            _ticks.Reset();
            DrawPhase();
            return 0f;
        }

        public override void UseLight(VisorHudLight light)
        {
            if (!Built)
            {
                // The objects went with the root; the parts, the model and the print's clock stay for the next build.
                ForgetObjects();
                return;
            }

            if (!Drawn)
                return;

            for (int i = 0; i < _texts.Length; i++)
                _texts[i].UseLight(light);
            _timer.UseLight(light);
            _line.UseLight(light);
            _start.UseLight(light);
            _end.UseLight(light);
            for (int i = 0; i < _boxes.Length; i++)
                _boxes[i].UseLight(light);
            _titleCaret.UseLight(light);
            _lineCaret.UseLight(light);
            _spineInk.material = light != null ? light.GraphicMaterial : null;
            if (light != null)
                light.Cover(this, VisorContractCardTable.CoverLeft, VisorContractCardTable.CoverTop, VisorContractCardTable.CoverRight,
                    VisorContractCardTable.CoverBottom, VisorHudScanLook.TopLine);
            FollowGlow();
        }

        /// <summary>
        /// The stock card's visuals and the stock belt's leaves by name, never the card's root, which keeps Contracted's mode
        /// fade and holds the belt, nor the belt's root or ticker viewport, whose groups Contracted writes every frame.
        /// </summary>
        protected override HudSurfaceAttachment ClaimStock(Transform stockRoot)
        {
            _card = stockRoot;
            _modeGroup = stockRoot.GetComponent<CanvasGroup>();
            _hudGroup = HairlineContractLook.ContractHudGroup(stockRoot);
            return new VisorStockLeaves(stockRoot, HairlineContractLook.StockVisualAndBeltPaths);
        }

        protected override void Build(RectTransform root)
        {
            if (_lineGroup == null && !CopyParts())
                return;

            TMP_FontAsset font = Font();
            _fontHasEllipsis = VisorTopLineFont.Draws(font, '\u2026');
            root.gameObject.AddComponent<Canvas>();
            _line = VisorFrameMeshPair.Create(root, "Line", _lineGroup);
            _start = VisorFrameMeshPair.Create(root, "StartTick", _startGroup);
            _end = VisorFrameMeshPair.Create(root, "EndTick", _endGroup);
            _spineGlow = VisorFrameInk.Create(root, "SpineGlow", _spine, true);
            _bandGlow = VisorFrameInk.Create(root, "TextGlow", _bands, true);
            _spineInk = VisorFrameInk.Create(root, "SpineInk", _spine, false);
            _spineGlow.CostPart = _bandGlow.CostPart = _spineInk.CostPart = VisorFrameCost.Mesh;
            for (int i = 0; i < _boxes.Length; i++)
                _boxes[i] = VisorFrameMeshPair.Create(root, "Box" + i, _boxGroups[i]);
            _titleCaret = VisorFrameMeshPair.Create(root, "TitleCaret", _titleCaretGroup);
            _lineCaret = VisorFrameMeshPair.Create(root, "LineCaret", _lineCaretGroup);

            _model.SetAdvance(MeasureAdvance(root, font));
            _texts[TitleText] = Label(root, "Title", font, VisorContractCardTable.TitleCap, VisorContractCardTable.TitleLevel,
                TextAlignmentOptions.BaselineLeft);
            _texts[TitleText].SetSpacing(VisorContractCardTable.TitleSpacing);
            for (int i = 0; i < VisorContractCardModel.Lines; i++)
                _texts[1 + i] = Label(root, "Line" + i, font, VisorContractCardModel.CapOf(i), VisorContractCardTable.PlainLevel,
                    TextAlignmentOptions.BaselineLeft);
            _timer = Label(root, "Timer", font, VisorContractCardTable.TimerCap, VisorContractCardTable.TimerLevel,
                TextAlignmentOptions.BaselineRight);
            VisorContractCardModel.TitleAnchor(out float x, out float y);
            _texts[TitleText].Place(x, y, VisorContractCardModel.Slope, 0f);
            VisorContractCardModel.TimerAnchor(out x, out y);
            _timer.Place(x, y, VisorContractCardModel.Slope, 0f);
            for (int i = 0; i < _shown.Length; i++)
                _shown[i] = -1;
            _spineMarks = -1;
            _timerShown = true;
            _bandsDirty = true;

            // Each pair is its edge, glow and halo, then its ink: the inks move after every edge, glow, halo and label.
            _line.Light.transform.SetAsLastSibling();
            _start.Light.transform.SetAsLastSibling();
            _end.Light.transform.SetAsLastSibling();
            _spineInk.transform.SetAsLastSibling();
            for (int i = 0; i < _boxes.Length; i++)
                _boxes[i].Light.transform.SetAsLastSibling();
            _titleCaret.Light.transform.SetAsLastSibling();
            _lineCaret.Light.transform.SetAsLastSibling();

            root.gameObject.AddComponent<Driver>().Owner = this;
            SetGroupAlpha(SourceAlpha());
            // The measured advance and the font's ellipsis may cut the lines again.
            Read();
            _timer.SetText(_model.Timer);
            DrawLines();
            FollowGlow();
            if (_model.Phase == VisorContractPhase.Printing)
                _ticks.Follow(PrintCount(_model.At(Time.unscaledTime - _introAt)));
            DrawPhase();
        }

        protected override void ReleaseOtherStock()
        {
            _released = true;
            if (_source == null)
                return;
            _source.Changed -= _onChanged;
            _source = null;
        }

        // Copies the card's parts out of the bundle (ImmersiveThemePackage.ContractCardMeshParts); false, and nothing kept, while one
        // is missing. The line and its ticks move from where contract.fbx authors them onto the table's line; the boxes and carets
        // are placed on it as they draw.
        private bool CopyParts()
        {
            VisorMeshPart line = ImmersiveThemePackage.Part(ImmersiveThemePackage.ContractLine);
            VisorMeshPart start = ImmersiveThemePackage.Part(ImmersiveThemePackage.ContractStartTick);
            VisorMeshPart end = ImmersiveThemePackage.Part(ImmersiveThemePackage.ContractEndTick);
            VisorMeshPart open = ImmersiveThemePackage.Part(ImmersiveThemePackage.ContractBoxOpen);
            VisorMeshPart done = ImmersiveThemePackage.Part(ImmersiveThemePackage.ContractBoxDone);
            VisorMeshPart failed = ImmersiveThemePackage.Part(ImmersiveThemePackage.ContractBoxFailed);
            VisorMeshPart titleCaret = ImmersiveThemePackage.Part(ImmersiveThemePackage.ContractCaretTitle);
            VisorMeshPart lineCaret = ImmersiveThemePackage.Part(ImmersiveThemePackage.ContractCaretGoal);
            if (line == null || start == null || end == null || open == null || done == null || failed == null || titleCaret == null
                || lineCaret == null)
                return false;

            _lineGroup = new VisorMeshGroup(new VisorMeshPart(LineFill, line.Positions, line.Colours, line.Channel1, line.Triangles));
            _lineGroup.SetLevel(0, VisorContractCardTable.LineLevel);
            _lineGroup.Place(0f, VisorFrameLayout.TopLineShift, 0f);
            _startGroup = new VisorMeshGroup(start);
            _startGroup.Place(0f, VisorFrameLayout.TopLineShift, 0f);
            _endGroup = new VisorMeshGroup(end);
            _endGroup.Place(0f, VisorFrameLayout.TopLineShift, 0f);
            for (int i = 0; i < _boxGroups.Length; i++)
                _boxGroups[i] = new VisorMeshGroup(open, done, failed);
            _titleCaretGroup = new VisorMeshGroup(titleCaret);
            _lineCaretGroup = new VisorMeshGroup(lineCaret);
            return true;
        }

        // The top line's face's advance, measured at the timer's cap, the largest; a line that falls back to the frame font is
        // no wider (its advance per cap is the smaller).
        private static float MeasureAdvance(RectTransform root, TMP_FontAsset font) =>
            VisorFontRuler.AdvancePerCap(root, font, VisorContractCardTable.TimerCap, ImmersiveStyle.DefaultAdvancePerCap, true);

        private static VisorFrameLabel Label(RectTransform root, string name, TMP_FontAsset font, float cap, float level,
            TextAlignmentOptions alignment) =>
            new VisorFrameLabel(root, name, font, cap, level, alignment, ImmersiveStyle.Frame, topLine: true);

        // Once a frame: the group's alpha from the card's fade, the glow at the light's, and the print's step while it runs.
        private void Tick()
        {
            VisorHudLight.Follow();
            SetGroupAlpha(SourceAlpha());
            if (!Drawn)
                return;
            FollowGlow();
            if (_model.Phase == VisorContractPhase.Printing)
                Step();
        }

        private void OnSourceChanged()
        {
            if (_released)
                return;

            VisorContractPhase phase = _model.Phase;
            VisorContractFields changed = Read();
            if (changed != VisorContractFields.None || _model.Phase != phase)
                Take(changed);
        }

        // The source's card into the model; a text that changed shows again from its new start.
        private VisorContractFields Read()
        {
            HudContractCardState state = _source?.Current;
            VisorContractFields changed = state != null
                ? _model.Set(state.Title, state.Objectives, state.Goal, state.GoalContext, state.MarksDone, state.MarksTotal, state.Timer,
                    state.HasSide, state.Side, state.Fault, state.BeltText, _fontHasEllipsis)
                : _model.Set(null, null, null, null, 0, 0, null, false, default, null, null, _fontHasEllipsis);
            if ((changed & VisorContractFields.Title) != 0)
                Forget(TitleText);
            for (int i = 0; i < VisorContractCardModel.Lines; i++)
            {
                if ((changed & VisorContractCardModel.LineField(i)) != 0)
                    Forget(1 + i);
            }

            return changed;
        }

        private void Forget(int text) => _shown[text] = -1;

        // The changed fields written, then the card as its phase shows it.
        private void Take(VisorContractFields changed)
        {
            if (!Drawn)
                return;
            if ((changed & VisorContractFields.Timer) != 0)
            {
                _timer.SetText(_model.Timer);
                _bandsDirty = true;
            }

            if ((changed & ~(VisorContractFields.Title | VisorContractFields.Timer)) != 0)
                DrawLines();
            DrawPhase();
        }

        // A printing card at its clock; an empty one blank and a card at rest whole.
        private void DrawPhase()
        {
            if (!Drawn)
                return;
            if (_model.Phase == VisorContractPhase.Printing)
            {
                Step();
            }
            else
            {
                VisorContractFrame frame = _model.At(0f);
                DrawFrame(frame);
                _ticks.Follow(PrintCount(frame));
            }
            ReportBox();
        }

        public void UseInk(VisorInk ink)
        {
            if (!ReferenceEquals(ink, _visorInk))
                _visorInk?.Clear(this);
            _visorInk = ink;
            ReportBox();
        }

        protected override void ShowsChanged() => ReportBox();

        // The card's cover box, the light's own constants without a margin, while the card has content and shows.
        private void ReportBox()
        {
            if (_visorInk == null)
                return;

            if (Drawn && Shows && _model.Phase != VisorContractPhase.Empty)
                _visorInk.Report(this, VisorContractCardTable.CoverLeft, VisorContractCardTable.CoverTop, VisorContractCardTable.CoverRight,
                    VisorContractCardTable.CoverBottom);
            else
                _visorInk.Clear(this);
        }

        // The print at its clock; the step stops once it has settled.
        private void Step()
        {
            VisorContractFrame frame = _model.At(Time.unscaledTime - _introAt);
            DrawFrame(frame);
            _ticks.Step(HudThemeAudio.Out, Time.unscaledTime, PrintCount(frame),
                VisorTypingTicks.Heard(Shows, GameplayUiVisibility.IsVisible, HudDropoutCues.Silent), UnityEngine.Random.value);
            if (frame.Settled)
                _model.Settle();
        }

        // The characters of the print that show: the title's and the lines'.
        private static int PrintCount(in VisorContractFrame frame) => frame.TitleChars + frame.Printed;

        // Every object as frame says, each written only where it differs from what it draws; the glow bands again after a text
        // or its look changed.
        private void DrawFrame(in VisorContractFrame frame)
        {
            float lineLevel = VisorContractCardTable.LineLevel;
            _line.SetValue(frame.LineShare);
            SetPairLevel(_start, _model.Phase != VisorContractPhase.Empty ? lineLevel : 0f);
            SetPairLevel(_end, frame.EndTick ? lineLevel : 0f);
            ShowPrefix(TitleText, frame.TitleChars);
            for (int i = 0; i < VisorContractCardModel.Lines; i++)
                ShowPrefix(1 + i, _model.CharsOf(i, frame.Printed));
            bool timer = frame.Timer && _model.Timer.Length > 0;
            if (timer != _timerShown)
            {
                _timerShown = timer;
                _timer.Show(timer);
                _bandsDirty = true;
            }

            int marks = 0;
            for (int i = 0; i < VisorContractCardModel.Lines; i++)
            {
                if (_model.MarkShown(i, frame))
                    marks |= 1 << i;
            }

            for (int i = 0; i < _boxes.Length; i++)
            {
                VisorContractMark mark = _model.Mark(i);
                float level = (marks & (1 << i)) != 0 ? VisorContractCardModel.BoxLevel(mark) : 0f;
                bool open = mark == VisorContractMark.Current || mark == VisorContractMark.Upcoming;
                VisorMeshGroup group = _boxes[i].Group;
                bool changed = group.SetLevel(OpenBox, open ? level : 0f);
                changed |= group.SetLevel(DoneBox, mark == VisorContractMark.Done ? level : 0f);
                changed |= group.SetLevel(FailedBox, mark == VisorContractMark.Failed ? level : 0f);
                Redraw(_boxes[i], changed);
            }

            if (marks != _spineMarks)
                DrawSpine(marks);
            ShowCaret(_titleCaret, frame.TitleCaret, frame.TitleCaretX, frame.TitleCaretY, VisorContractCardTable.TitleCaretLevel);
            ShowCaret(_lineCaret, frame.LineCaret, frame.LineCaretX, frame.LineCaretY, VisorContractCardTable.LineCaretLevel);
            if (_bandsDirty)
                DrawBands();
        }

        // The spine from under the line down to the last mark shown, broken around each box, and a branch to each fault or belt line
        // whose mark shows; nothing while no mark shows.
        private void DrawSpine(int marks)
        {
            _spineMarks = marks;
            _spine.Clear();
            float x = VisorContractCardTable.SpineX;
            float y = VisorContractCardModel.SpineTop;
            for (int i = 0; i < VisorContractCardModel.Lines; i++)
            {
                if ((marks & (1 << i)) == 0)
                    continue;
                _model.SpineBreak(i, out float above, out float below);
                if (above > y)
                    _spine.Line(x, y, x, above, VisorContractCardTable.SpineLevel, VisorContractCardTable.SpineWidth, ImmersiveStyle.Frame);
                y = below;
                if (_model.Mark(i) == VisorContractMark.Branch)
                {
                    _model.Branch(i, out float x0, out float y0, out float x1, out float y1);
                    _spine.Line(x0, y0, x1, y1, VisorContractCardTable.BranchLevel, VisorContractCardTable.BranchWidth, ImmersiveStyle.Frame);
                }
            }

            _spineGlow.SetVerticesDirty();
            _spineInk.SetVerticesDirty();
        }

        // Each shown text's glow band under the texts.
        private void DrawBands()
        {
            _bandsDirty = false;
            _bands.Clear();
            for (int i = 0; i < _texts.Length; i++)
                _texts[i].AddBand(_bands);
            _timer.AddBand(_bands);
            _bandGlow.SetVerticesDirty();
        }

        // Each line's label, box and look where the model puts them; a changed line shows again from its new start.
        private void DrawLines()
        {
            for (int i = 0; i < VisorContractCardModel.Lines; i++)
            {
                VisorContractMark mark = _model.Mark(i);
                VisorFrameLabel label = _texts[1 + i];
                _model.LineAnchor(i, out float x, out float y);
                label.Place(x, y, VisorContractCardModel.Slope, 0f);
                label.SetColour(VisorContractCardModel.InkOf(mark));
                label.SetLevel(VisorContractCardModel.TextLevel(mark));
                if (i < _boxes.Length)
                {
                    _model.BoxOrigin(i, out float boxX, out float boxY);
                    _boxes[i].Place(boxX, boxY, 0f, VisorContractCardModel.BoxOf(i) / VisorContractCardTable.BoxSide);
                }
            }

            _spineMarks = -1;
            _bandsDirty = true;
        }

        // A label's first count characters of its whole text, hidden at none; written when the count moved.
        private void ShowPrefix(int text, int count)
        {
            if (count == _shown[text])
                return;
            _shown[text] = count;
            _bandsDirty = true;
            VisorFrameLabel label = _texts[text];
            if (count > 0)
                label.SetText(text == TitleText ? _model.Title : _model.Text(text - 1), count);
            label.Show(count > 0);
        }

        // The top line's glow at the light's, on every part, the spine and the bands; each redraws only when its glow changed.
        private void FollowGlow()
        {
            float factor = VisorHudLight.Glow;
            float cap = VisorHudLight.GlowCap;
            _line.SetGlow(factor, cap);
            _start.SetGlow(factor, cap);
            _end.SetGlow(factor, cap);
            for (int i = 0; i < _boxes.Length; i++)
                _boxes[i].SetGlow(factor, cap);
            _titleCaret.SetGlow(factor, cap);
            _lineCaret.SetGlow(factor, cap);
            if (_spineGlow.SetGlow(factor, cap))
                _spineGlow.SetVerticesDirty();
            if (_bandGlow.SetGlow(factor, cap))
                _bandGlow.SetVerticesDirty();
        }

        // 0 while the card root is hidden (Contracted hides its adapter while the HUD is hidden or paused); else the
        // card's mode fade times the contract HUD's fade.
        private float SourceAlpha()
        {
            Transform card = _card;
            if (card == null || !card.gameObject.activeInHierarchy)
                return 0f;

            float alpha = _modeGroup != null ? _modeGroup.alpha : 1f;
            return _hudGroup != null ? alpha * _hudGroup.alpha : alpha;
        }

        private void ForgetObjects()
        {
            _line = _start = _end = _titleCaret = _lineCaret = null;
            _spineGlow = _bandGlow = _spineInk = null;
            _timer = null;
            Array.Clear(_boxes, 0, _boxes.Length);
            Array.Clear(_texts, 0, _texts.Length);
        }

        // A caret placed at its left edge and bottom on its baseline, leaning with the line, at level while shown.
        private static void ShowCaret(VisorFrameMeshPair caret, bool shown, float x, float y, float level)
        {
            if (shown)
                caret.Place(x, y, VisorContractCardModel.Slope);
            SetPairLevel(caret, shown ? level : 0f);
        }

        // Each of these groups holds one part: it draws at level, 0 hiding it.
        private static void SetPairLevel(VisorFrameMeshPair pair, float level) => Redraw(pair, pair.Group.SetLevel(0, level));

        // A changed group redraws both of its graphics.
        private static void Redraw(VisorFrameMeshPair pair, bool changed)
        {
            if (!changed)
                return;

            pair.Under.SetVerticesDirty();
            pair.Light.SetVerticesDirty();
        }

        /// <summary>Runs the attachment's frame step from the glass root it lives on.</summary>
        private sealed class Driver : MonoBehaviour
        {
            internal VisorFrameContractAttachment Owner;

            private void LateUpdate() => Owner?.Tick();
        }
    }
}
