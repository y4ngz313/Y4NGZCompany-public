using System.Collections.Generic;
using TMPro;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>Draws <see cref="HudSurface.Chat"/> on the Immersive frame: the stock log's last rows and the typed row at the glass's lower left.</summary>
    [ImmersiveSurface(HudSurface.Chat)]
    internal sealed class VisorFrameChatRenderer : VisorFrameRenderer
    {
        private readonly List<VisorFrameAttachment> _attachments = new List<VisorFrameAttachment>(1);

        internal override bool HasLiveAttachment => VisorFrameAttachment.AnyLive(_attachments);

        public override HudSurfaceAttachment Attach(Transform root) =>
            VisorFrameAttachment.Open(new VisorFrameChatAttachment(), root, _attachments);
    }

    /// <summary>
    /// The frame's chat (<see cref="IHudChatView"/>, fed by <c>ChatCoverage</c> as Hairline's Chat prefab is): every rule
    /// lives in <see cref="VisorChatModel"/>, this draws what it says. A message is a name label and a text label bound to
    /// the model's row object for as long as it shows, so a row that shifts up only moves; a label's text is written when
    /// the row's <see cref="VisorChatRow.Revision"/> changes. The spine and the typed row's underline are authored parts
    /// reshaped by the model's deltas (the underline's lean is taken out of its copy and put back by its group's placement),
    /// the marker and the caret authored parts moved to the newest row and the caret; each part draws at the model's level.
    /// The typed text and the caret index are read from the stock input field, which keeps typing, submitting and cancelling
    /// as the stock game has it; <see cref="SetInput"/> only says whether the player is composing. Of the stock chat the
    /// claim hides what the frame replaces (<see cref="VisorChatStock"/>). All edges and halos draw before every ink, in
    /// a nested canvas of their own, so a step or a keystroke re-batches only the chat. The frame step runs once a frame
    /// from <see cref="SetAlpha"/>, which carries the chat's presence and eases the chat's lift: it rises over the
    /// visor radar's corner (<see cref="VisorChatCorner"/>), its rows, spine, underline, light cover and ink box with it,
    /// and stays home while the landing moon card shows.
    /// </summary>
    internal sealed class VisorFrameChatAttachment : VisorFrameAttachment, IHudChatView, IVisorInkUser
    {
        // The light's cover reaches this far past the chat's extent, as the vitals' does.
        private const float CoverMargin = 8f;

        private readonly VisorChatModel _model = new VisorChatModel();
        private readonly VisorTextWidth _measure;
        private readonly VisorFrameLabel[] _names = new VisorFrameLabel[VisorChatModel.Slots];
        private readonly VisorFrameLabel[] _texts = new VisorFrameLabel[VisorChatModel.Slots];
        private readonly float[] _nameWidths = new float[VisorChatModel.Slots];
        private readonly int[] _revisions = new int[VisorChatModel.Slots]; // the row revision each label pair shows
        // The parts as groups, copied on the first build that finds them all and kept for the attachment's life.
        private VisorMeshGroup _spineGroup;
        private VisorMeshGroup _lineGroup;
        private VisorMeshGroup _markerGroup;
        private VisorMeshGroup _caretGroup;
        private VisorFrameBounds _cover; // frame px
        private VisorInk _visorInk;
        // The objects of the current build; null while there are none.
        private VisorFrameMeshPair _spine;
        private VisorFrameMeshPair _line;
        private VisorFrameMeshPair _marker;
        private VisorFrameMeshPair _caret;
        private VisorFrameLabel _typed;
        private VisorFrameLabel _ruler;
        private string _log = string.Empty;
        private int _drawnVersion;
        private bool _composing;
        private VisorFrameBounds _covered; // _cover raised by the lift, frame px
        private VisorHudLight _light;
        private readonly ChatLiftTween _lift = new ChatLiftTween();
        private int _liftFrame = -1;
        private float _cardUntil; // unscaled time the moon card's clip and fade out last until

        internal VisorFrameChatAttachment()
            : base("VisorFrameChat")
        {
            _measure = Measure;
        }

        // The objects exist: built, with every part found.
        private bool Drawn => Built && _spine != null;

        /// <summary>The stock log, kept until <see cref="SetAlpha"/> hands it to the model with the typing.</summary>
        public void SetLog(string text) => _log = text ?? string.Empty;

        /// <summary>Whether the player is composing; the typed text comes from the stock input field.</summary>
        public void SetInput(string text, bool shown) => _composing = shown;

        /// <summary>The frame has no plate or rule.</summary>
        public void SetChrome(bool shown)
        {
        }

        /// <summary>The frame draws no hint.</summary>
        public void SetHint(string text, bool shown)
        {
        }

        /// <summary>The chat's presence once a frame; the frame step runs here, after the frame's feeds.</summary>
        public void SetAlpha(float alpha)
        {
            VisorHudLight.Follow();
            SetGroupAlpha(alpha);
            float now = Time.unscaledTime;
            StepLift(now);
            if (!Drawn)
            {
                _model.SetLog(_log, now);
                return;
            }

            // The typing goes in first: a line the player sends arrives in the same feed that ends the typing, and it rises
            // into the row the typed text leaves.
            _model.SetTyping(_composing, now);
            _model.SetLog(_log, now);
            if (_composing)
            {
                HUDManager hud = HUDManager.Instance;
                TMP_InputField field = hud != null ? hud.chatTextField : null;
                if (field != null)
                    _model.SetTyped(field.text, field.caretPosition);
            }

            _model.Step(now);
            if (_model.Version != _drawnVersion)
                Draw();
        }

        // The lift once a frame: the corner's limit, or home while the landing moon card shows (its clip and its fade
        // out), eased by the tween with unscaled time; more than one call in a frame steps it once.
        private void StepLift(float now)
        {
            if (PlanetCardPresenter.PlayingIntro(HUDManager.Instance) != 0)
                _cardUntil = now + VisorMoonCardModel.FadeOutSeconds;

            _lift.Retarget(VisorChatModel.LiftTarget(VisorChatCorner.Limit, now < _cardUntil));
            _model.SetLift(_lift.Step(Time.frameCount != _liftFrame ? Time.unscaledDeltaTime : 0f));
            _liftFrame = Time.frameCount;
        }

        public override void UseLight(VisorHudLight light)
        {
            _light = light;
            if (!Built)
            {
                // The objects went with the root.
                _spine = _line = _marker = _caret = null;
                return;
            }

            if (!Drawn)
                return;

            for (int i = 0; i < _names.Length; i++)
            {
                _names[i].UseLight(light);
                _texts[i].UseLight(light);
            }

            _typed.UseLight(light);
            _ruler.UseLight(light);
            _spine.UseLight(light);
            _line.UseLight(light);
            _marker.UseLight(light);
            _caret.UseLight(light);
            CoverLight();
        }

        public void UseInk(VisorInk ink)
        {
            if (!ReferenceEquals(ink, _visorInk))
                _visorInk?.Clear(this);
            _visorInk = ink;
            ReportInk();
        }

        protected override void ShowsChanged() => ReportInk();

        // The chat's whole extent (the same box the light covers, without its margin) while it shows a row or the typing; it
        // moves with neither the rows' text nor their count, only with the chat showing or going.
        private void ReportInk()
        {
            if (_visorInk == null)
                return;

            if (Drawn && Shows && Up())
                _visorInk.Report(this, _covered.Left, _covered.Top, _covered.Right, _covered.Bottom);
            else
                _visorInk.Clear(this);
        }

        private bool Up()
        {
            if (_model.Typing)
                return true;
            for (int slot = 0; slot < VisorChatModel.Slots; slot++)
            {
                if (_model.Row(slot).Active)
                    return true;
            }

            return false;
        }

        /// <summary>The stock chat's plate, log, typing indicator and input field's visuals, never the field itself.</summary>
        protected override HudSurfaceAttachment ClaimStock(Transform stockRoot) => VisorChatStock.Claim(stockRoot);

        protected override void Build(RectTransform root)
        {
            if (_spineGroup == null && !CopyParts())
                return;

            TMP_FontAsset font = Font();
            string ellipsis = font != null && font.HasCharacter('\u2026', true, true) ? "\u2026" : "...";
            root.gameObject.AddComponent<Canvas>();
            _spine = VisorFrameMeshPair.Create(root, "Spine", _spineGroup);
            _line = VisorFrameMeshPair.Create(root, "Underline", _lineGroup);
            _marker = VisorFrameMeshPair.Create(root, "Marker", _markerGroup);
            _caret = VisorFrameMeshPair.Create(root, "Caret", _caretGroup);

            _ruler = Label(root, "Ruler", font, VisorChatModel.TextCap, false);
            _ruler.Show(false);
            for (int i = 0; i < _names.Length; i++)
            {
                _names[i] = Label(root, "Name" + i, font, VisorChatModel.NameCap, VisorChatModel.NameHeavy);
                _names[i].SetSpacing(VisorChatModel.NameSpacing);
                _texts[i] = Label(root, "Text" + i, font, VisorChatModel.TextCap, false);
                _revisions[i] = int.MinValue;
            }

            _typed = Label(root, "Typed", font, VisorChatModel.TextCap, false);

            // Each pair is its edge and halo, then its ink: the inks move behind every edge, halo and label.
            _spine.Light.transform.SetAsLastSibling();
            _line.Light.transform.SetAsLastSibling();
            _marker.Light.transform.SetAsLastSibling();
            _caret.Light.transform.SetAsLastSibling();

            // A new font or ellipsis reshapes every row, and the whole state draws again with no step replayed.
            _model.SetMeasure(_measure, ellipsis);
            Draw();
        }

        // Copies every part out of the bundle; false, and nothing kept, while one is missing.
        private bool CopyParts()
        {
            VisorMeshPart spine = ImmersiveThemePackage.Part(ImmersiveThemePackage.ChatSpine);
            VisorMeshPart line = TypingLine();
            VisorMeshPart marker = ImmersiveThemePackage.Part(ImmersiveThemePackage.ChatMarker);
            VisorMeshPart caret = ImmersiveThemePackage.Part(ImmersiveThemePackage.ChatCaret);
            if (spine == null || line == null || marker == null || caret == null)
                return false;

            _spineGroup = new VisorMeshGroup(spine);
            _lineGroup = new VisorMeshGroup(line);
            _markerGroup = new VisorMeshGroup(marker);
            _caretGroup = new VisorMeshGroup(caret);
            // Where anything of the chat can lie: the authored spine, the typing line with its lean, the widest row at the
            // highest slot, the marker's left end and the caret's right end at the widest typed row.
            float right = VisorChatModel.TextStart + VisorChatModel.RowLimit;
            VisorFrameBounds lineBounds = VisorFrameBounds.Of(line, -1);
            float leanLeft = VisorChatModel.UnderlineLean * lineBounds.Left;
            float leanRight = VisorChatModel.UnderlineLean * lineBounds.Right;
            _cover = VisorFrameBounds.Of(spine, -1).Union(lineBounds).With(
                lineBounds.Left, lineBounds.Top + Mathf.Min(leanLeft, leanRight), lineBounds.Right, lineBounds.Bottom + Mathf.Max(leanLeft, leanRight)).With(
                VisorChatModel.TextStart + VisorFrameBounds.Of(marker, -1).Left,
                VisorChatModel.BaselineY(VisorChatModel.Slots, right) - VisorChatModel.TextCap,
                right + VisorChatModel.CaretGap + VisorFrameBounds.Of(caret, -1).Right,
                VisorChatModel.BaselineY(0f, VisorChatModel.TextStart));
            _covered = _cover;
            return true;
        }

        // The typing line with its lean taken out of the vertices before the part that is kept reads them, so a reshape
        // along x keeps the stroke straight; its group's placement puts the lean back. The shared copy is the part's own,
        // so it is changed in place and read again.
        private static VisorMeshPart TypingLine()
        {
            VisorMeshPart authored = ImmersiveThemePackage.Part(ImmersiveThemePackage.ChatTypingLine);
            if (authored == null)
                return null;

            VisorChatModel.Unlean(authored.Positions, VisorChatModel.UnderlineLean);
            return new VisorMeshPart(ImmersiveThemePackage.ChatTypingLine, authored.Positions, authored.Colours, authored.Channel1, authored.Triangles);
        }

        // Every chat label's edge keeps the vitals texts' clearance inside the atlas padding, so the light shows no glyph box.
        private static VisorFrameLabel Label(RectTransform root, string name, TMP_FontAsset font, float cap, bool heavy) =>
            new VisorFrameLabel(root, name, font, cap, 0f, TextAlignmentOptions.BaselineLeft, ImmersiveStyle.Frame, heavy,
                edgeClear: VisorVitalsTexts.EdgeClearPx);

        // Writes every drawn value of the model: each label pair by its row, the typed row, the lines, the marker and the caret.
        private void Draw()
        {
            for (int slot = 0; slot < _names.Length; slot++)
                DrawRow(slot, _model.Row(slot));

            bool typing = _model.Typing;
            _typed.Show(typing);
            if (typing)
            {
                _typed.SetText(_model.TypedShown);
                _typed.Place(VisorChatModel.TextStart, _model.Y(0f, VisorChatModel.TextStart), _model.TypedSlope, 0f);
            }

            _typed.SetLevel(_model.TypedLevel);
            _caret.Place(_model.CaretX, _model.CaretY, 0f);
            VisorChatRow fresh = _model.Fresh;
            if (fresh != null)
                _marker.Place(VisorChatModel.TextStart, _model.Y(fresh.RowsUp, VisorChatModel.TextStart), 0f);
            _spine.Place(0f, _model.SpineLift, 0f);
            _line.Place(0f, _model.UnderlineLift, _model.UnderlineLeanNow);
            ReshapeSpine(_model.SpineDelta);
            ReshapeUnderline(_model.UnderlineDelta);
            SetPartLevel(ImmersiveThemePackage.ChatSpine, _model.SpineLevel);
            SetPartLevel(ImmersiveThemePackage.ChatTypingLine, _model.UnderlineLevel);
            SetPartLevel(ImmersiveThemePackage.ChatMarker, fresh != null ? fresh.MarkerLevel : 0f);
            SetPartLevel(ImmersiveThemePackage.ChatCaret, _model.TypedLevel);
            Raise();
            _drawnVersion = _model.Version;
            ReportInk();
        }

        // The chat's extent raised by the lift: the top follows the highest row's right end, the bottom the spine's foot.
        // The light's cover moves with it.
        private void Raise()
        {
            float right = VisorChatModel.TextStart + VisorChatModel.RowLimit;
            VisorFrameBounds raised = new VisorFrameBounds(_cover.Left,
                _cover.Top + _model.Y(VisorChatModel.Slots, right) - VisorChatModel.BaselineY(VisorChatModel.Slots, right),
                _cover.Right, _cover.Bottom + _model.SpineLift);
            if (raised.Top == _covered.Top && raised.Bottom == _covered.Bottom)
                return;

            _covered = raised;
            CoverLight();
        }

        private void CoverLight() =>
            _light?.Cover(this, _covered.Left - CoverMargin, _covered.Top - CoverMargin, _covered.Right + CoverMargin, _covered.Bottom + CoverMargin);

        private void DrawRow(int slot, VisorChatRow row)
        {
            VisorFrameLabel name = _names[slot];
            VisorFrameLabel text = _texts[slot];
            if (!row.Active)
            {
                name.Show(false);
                text.Show(false);
                return;
            }

            if (row.Revision != _revisions[slot])
                Reshape(slot, row);

            bool named = row.ShownName != null;
            name.Show(named);
            if (named)
            {
                name.Place(VisorChatModel.TextStart, _model.Y(row.RowsUp, VisorChatModel.TextStart), row.Slope, 0f);
                name.SetLevel(row.NameLevel);
            }

            text.Show(true);
            text.Place(row.TextX, _model.Y(row.RowsUp, row.TextX), row.Slope, 0f);
            text.SetLevel(row.TextLevel);
        }

        // The row took a new entry or the measure changed: the name, then the text cut to the room the name leaves.
        private void Reshape(int slot, VisorChatRow row)
        {
            _revisions[slot] = row.Revision;
            float nameWidth = 0f;
            if (row.ShownName != null)
            {
                if (_names[slot].SetText(row.ShownName))
                    _nameWidths[slot] = _names[slot].Measure();
                nameWidth = _nameWidths[slot];
            }

            _model.Shape(row, nameWidth);
            _texts[slot].SetText(row.Shown);
        }

        private float Measure(string text, in VisorText style)
        {
            _ruler.SetText(text);
            return _ruler.Measure();
        }

        // The spine's hook and top end move down by delta frame px while its bottom end holds.
        private void ReshapeSpine(float delta) =>
            Redraw(_spine, _spine.Group.Reshape(0, 0f, delta, VisorMeshAxis.Y, VisorChatModel.SpineCut, VisorChatModel.SpineHold));

        // The underline's right end and tick move right by delta frame px while its left end holds.
        private void ReshapeUnderline(float delta) =>
            Redraw(_line, _line.Group.Reshape(0, 0f, delta, VisorMeshAxis.X, VisorChatModel.UnderlineCut, VisorChatModel.UnderlineHold));

        // Each group holds one part: it draws at level, 0 hiding it.
        private void SetPartLevel(string part, float level)
        {
            VisorFrameMeshPair pair = part == ImmersiveThemePackage.ChatSpine ? _spine
                : part == ImmersiveThemePackage.ChatTypingLine ? _line
                : part == ImmersiveThemePackage.ChatMarker ? _marker
                : _caret;
            Redraw(pair, pair.Group.SetLevel(0, level));
        }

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
