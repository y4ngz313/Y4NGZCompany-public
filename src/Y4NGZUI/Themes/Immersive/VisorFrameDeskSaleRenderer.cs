using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>Draws <see cref="HudSurface.DeskSale"/> on the Immersive frame: the sale's receipt on the glass's upper right.</summary>
    [ImmersiveSurface(HudSurface.DeskSale)]
    internal sealed class VisorFrameDeskSaleRenderer : VisorFrameRenderer
    {
        private readonly List<VisorFrameAttachment> _attachments = new List<VisorFrameAttachment>(1);

        internal override bool HasLiveAttachment => VisorFrameAttachment.AnyLive(_attachments);

        public override HudSurfaceAttachment Attach(Transform root) =>
            VisorFrameAttachment.Open(new VisorFrameDeskSaleAttachment(), root, _attachments);
    }

    /// <summary>
    /// What the frame's receipt takes from <see cref="DeskSaleRenderer"/> beyond Core's <see cref="IHudDeskSaleView"/>,
    /// reached as <c>view as IVisorDeskSaleView</c>: the receipt itself, and whether it may show.
    /// </summary>
    internal interface IVisorDeskSaleView
    {
        /// <summary>The receipt to print, called where the receipt's rows are written: once per receipt.</summary>
        void SetReceipt(DeskSaleReceipt receipt);

        /// <summary>
        /// Called once a frame while the slot is bound, where the prefab layer is gated: false (no live receipt, a hidden
        /// HUD, a round reset) puts the receipt at alpha 0 at once; true lets its own fades show it.
        /// </summary>
        void SetVisible(bool visible);
    }

    /// <summary>
    /// The frame's desk-sale receipt: PAYCHECK and the number of objects sold over a rule, up to eight rows of name,
    /// <c>×N</c> and value (dimmed with NOT CREDITED for a line that earns no credits), a <c>+N MORE</c> line for the
    /// rest, a second rule, then TOTAL and the credits paid, every row laid out level and bent onto the glass
    /// (<see cref="VisorFrameGlassBend"/>). Every rule lives in <see cref="VisorDeskReceiptModel"/>; this draws what it
    /// says. The labels and the rules' strokes are built with the objects, under one nested canvas, and written once per
    /// receipt; the Show and Hide cues start the model's fades, and <see cref="SetVisible"/>, called by the renderer once a
    /// frame, sets the group's alpha from them while the receipt shows and returns at once while it stays hidden. The
    /// stock receipt stays hidden by the renderer's own claims, so this claims nothing.
    /// </summary>
    internal sealed class VisorFrameDeskSaleAttachment : VisorFrameAttachment, IHudDeskSaleView, IVisorDeskSaleView
    {
        private const int Rows = VisorDeskReceiptModel.Rows;

        private readonly VisorDeskReceiptModel _model = new VisorDeskReceiptModel();
        private readonly VisorFrameStrokes _strokes = new VisorFrameStrokes();
        private readonly VisorFrameLabel[] _names = new VisorFrameLabel[Rows];
        private readonly VisorFrameLabel[] _counts = new VisorFrameLabel[Rows];
        private readonly VisorFrameLabel[] _values = new VisorFrameLabel[Rows];
        private readonly VisorFrameLabel[] _uncredited = new VisorFrameLabel[Rows]; // NOT CREDITED, in the value column's place
        private DeskSaleReceipt _receipt;
        private VisorHudLight _light;
        private float _rulesAt = float.NaN; // the lower rule's flat y the strokes hold; NaN while they hold none
        // The objects of the current build; null while there are none.
        private VisorFrameInk _glow;
        private VisorFrameInk _ink;
        private VisorFrameLabel _paycheck;
        private VisorFrameLabel _sold;
        private VisorFrameLabel _more;
        private VisorFrameLabel _totalLabel;
        private VisorFrameLabel _total;

        internal VisorFrameDeskSaleAttachment()
            : base("VisorFrameDeskSale")
        {
        }

        // The objects exist: built, the last label included.
        private bool Drawn => Built && _total != null;

        public void SetReceipt(DeskSaleReceipt receipt)
        {
            if (ReferenceEquals(receipt, _receipt))
                return;
            _receipt = receipt;
            _model.Set(receipt?.Snapshot, receipt?.TotalValueText);
            // A new receipt waits hidden for its Show cue.
            SetGroupAlpha(_model.Alpha(Time.time));
            Draw();
        }

        public void SetVisible(bool visible)
        {
            if (!_model.SetVisible(visible))
                return;
            VisorHudLight.Follow();
            SetGroupAlpha(_model.Alpha(Time.time));
        }

        /// <summary>Show starts the receipt's fade in, Hide its fade out; each returns the fade's length, any other cue 0.</summary>
        public override float Play(HudMotionCue cue)
        {
            if (cue == HudMotionCue.Show)
                return _model.Show(Time.time);
            if (cue == HudMotionCue.Hide)
                return _model.Hide(Time.time);
            return 0f;
        }

        /// <summary>Nothing: the heading is PAYCHECK and the number of objects sold, from the receipt (<see cref="SetReceipt"/>).</summary>
        public void SetHeading(string text)
        {
        }

        /// <summary>Nothing: the rows come from the receipt's lines (<see cref="SetReceipt"/>).</summary>
        public void SetRows(ReadOnlySpan<HudDeskSaleRow> rows)
        {
        }

        /// <summary>Nothing: the receipt never scrolls; past eight rows it prints <c>+N MORE</c>.</summary>
        public void SetScroll(float fraction)
        {
        }

        /// <summary>Nothing: the glass has no scroll hint.</summary>
        public void SetScrollHint(string text)
        {
        }

        /// <summary>Nothing: TOTAL and the credits paid come with the receipt (<see cref="SetReceipt"/>).</summary>
        public void SetTotal(string label, string value)
        {
        }

        public override void UseLight(VisorHudLight light)
        {
            if (!Built)
            {
                // The objects went with the root; the model, its fades and the strokes stay for the next build.
                _light = null;
                ForgetObjects();
                return;
            }

            _light = light;
            if (!Drawn)
                return;

            _paycheck.UseLight(light);
            _sold.UseLight(light);
            for (int i = 0; i < Rows; i++)
            {
                _names[i].UseLight(light);
                _counts[i].UseLight(light);
                _values[i].UseLight(light);
                _uncredited[i].UseLight(light);
            }

            _more.UseLight(light);
            _totalLabel.UseLight(light);
            _total.UseLight(light);
            _ink.material = light != null ? light.GraphicMaterial : null;
            CoverLight();
        }

        /// <summary>The renderer's claims keep the stock receipt hidden while this draws: nothing to claim.</summary>
        protected override HudSurfaceAttachment ClaimStock(Transform stockRoot) => null;

        protected override void Build(RectTransform root)
        {
            TMP_FontAsset font = Font();
            root.gameObject.AddComponent<Canvas>();
            _glow = VisorFrameInk.Create(root, "RulesGlow", _strokes, true);
            _ink = VisorFrameInk.Create(root, "RulesInk", _strokes, false);
            _strokes.Clear();
            _rulesAt = float.NaN;
            _model.SetFont(VisorFontRuler.AdvancePerCap(root, font, VisorDeskReceiptTable.TotalCap, ImmersiveStyle.DefaultAdvancePerCap),
                font != null && font.HasCharacter('\u2026', true, true) ? "\u2026" : "...");

            _paycheck = Label(root, "Paycheck", font, VisorDeskReceiptTable.LabelCap, VisorDeskReceiptTable.LabelLevel,
                TextAlignmentOptions.BaselineLeft, VisorDeskReceiptTable.LabelSpacing);
            _paycheck.SetText(VisorDeskReceiptModel.PaycheckText);
            VisorFrameGlassBend.Place(_paycheck, VisorDeskReceiptTable.Left, VisorDeskReceiptTable.HeadingY);
            _sold = Label(root, "Sold", font, VisorDeskReceiptTable.LabelCap, VisorDeskReceiptTable.LabelLevel,
                TextAlignmentOptions.BaselineRight, VisorDeskReceiptTable.NoteSpacing);
            VisorFrameGlassBend.Place(_sold, VisorDeskReceiptTable.Right, VisorDeskReceiptTable.HeadingY);
            for (int i = 0; i < Rows; i++)
            {
                float y = VisorDeskReceiptModel.RowY(i);
                _names[i] = Label(root, "Name" + i, font, VisorDeskReceiptTable.NameCap, VisorDeskReceiptTable.NameLevel,
                    TextAlignmentOptions.BaselineLeft, VisorDeskReceiptTable.NameSpacing);
                VisorFrameGlassBend.Place(_names[i], VisorDeskReceiptTable.Left, y);
                _counts[i] = Label(root, "Count" + i, font, VisorDeskReceiptTable.CountCap, VisorDeskReceiptTable.CountLevel,
                    TextAlignmentOptions.BaselineRight, 0f);
                _values[i] = Label(root, "Value" + i, font, VisorDeskReceiptTable.ValueCap, VisorDeskReceiptTable.ValueLevel,
                    TextAlignmentOptions.BaselineRight, 0f, VisorDeskReceiptTable.ValueHeavy);
                VisorFrameGlassBend.Place(_values[i], VisorDeskReceiptTable.Right, y);
                _uncredited[i] = Label(root, "NotCredited" + i, font, VisorDeskReceiptTable.LabelCap,
                    VisorDeskReceiptTable.UncreditedLevel, TextAlignmentOptions.BaselineRight, VisorDeskReceiptTable.NoteSpacing);
                VisorFrameGlassBend.Place(_uncredited[i], VisorDeskReceiptTable.Right, y);
            }

            _more = Label(root, "More", font, VisorDeskReceiptTable.LabelCap, VisorDeskReceiptTable.LabelLevel,
                TextAlignmentOptions.BaselineLeft, VisorDeskReceiptTable.NoteSpacing);
            VisorFrameGlassBend.Place(_more, VisorDeskReceiptTable.Left, VisorDeskReceiptModel.MoreY);
            _totalLabel = Label(root, "TotalLabel", font, VisorDeskReceiptTable.LabelCap, VisorDeskReceiptTable.LabelLevel,
                TextAlignmentOptions.BaselineLeft, VisorDeskReceiptTable.LabelSpacing);
            _totalLabel.SetText(VisorDeskReceiptModel.TotalText);
            _total = Label(root, "Total", font, VisorDeskReceiptTable.TotalCap, VisorDeskReceiptTable.TotalLevel,
                TextAlignmentOptions.BaselineRight, VisorDeskReceiptTable.TotalSpacing);

            SetGroupAlpha(_model.Alpha(Time.time));
            Draw();
        }

        private static VisorFrameLabel Label(RectTransform root, string name, TMP_FontAsset font, float cap, float level,
            TextAlignmentOptions alignment, float spacing, bool heavy = false)
        {
            var label = new VisorFrameLabel(root, name, font, cap, level, alignment, ImmersiveStyle.Frame, heavy);
            label.SetSpacing(spacing);
            return label;
        }

        // Every text, level and moving place and the rules from the model: once per receipt and once per build.
        private void Draw()
        {
            if (!Drawn)
                return;

            bool receipt = _model.HasReceipt;
            _paycheck.Show(receipt);
            _sold.SetText(_model.Sold);
            _sold.Show(receipt);
            for (int i = 0; i < Rows; i++)
            {
                bool shown = i < _model.RowCount;
                bool credited = _model.Credited(i);
                _names[i].SetText(_model.Name(i));
                _names[i].SetLevel(_model.NameLevel(i));
                _counts[i].SetText(_model.Count(i));
                _counts[i].SetLevel(_model.CountLevel(i));
                VisorFrameGlassBend.Place(_counts[i], _model.CountRight(i), VisorDeskReceiptModel.RowY(i));
                (credited ? _values[i] : _uncredited[i]).SetText(_model.Value(i));
                _names[i].Show(shown);
                _counts[i].Show(shown);
                _values[i].Show(shown && credited);
                _uncredited[i].Show(shown && !credited);
            }

            _more.SetText(_model.More);
            _more.Show(_model.More.Length > 0);
            VisorFrameGlassBend.Place(_totalLabel, VisorDeskReceiptTable.Left, _model.TotalY);
            _totalLabel.Show(receipt);
            _total.SetText(_model.Total);
            VisorFrameGlassBend.Place(_total, VisorDeskReceiptTable.Right, _model.TotalValueY);
            _total.Show(receipt);
            DrawRules(receipt);
            CoverLight();
        }

        // The rule under the heading and the one under the last line, built again only when the lower one moves.
        private void DrawRules(bool receipt)
        {
            float at = receipt ? _model.LowerRuleY : float.NaN;
            if (at.Equals(_rulesAt))
                return;

            _rulesAt = at;
            _strokes.Clear();
            if (receipt)
            {
                Rule(VisorDeskReceiptModel.UpperRuleY);
                Rule(at);
            }

            _glow.SetVerticesDirty();
            _ink.SetVerticesDirty();
        }

        private void Rule(float y) =>
            VisorFrameGlassBend.Rule(_strokes, VisorDeskReceiptTable.Left, VisorDeskReceiptTable.Right, y,
                VisorDeskReceiptTable.RuleLevel, VisorDeskReceiptTable.RuleWidth, ImmersiveStyle.Frame);

        // The light covers the receipt's box and its halo; nothing without a receipt.
        private void CoverLight()
        {
            if (_light == null)
                return;
            if (!_model.HasReceipt)
            {
                _light.Cover(this, 0f, 0f, 0f, 0f);
                return;
            }

            const float margin = VisorDeskReceiptTable.CoverMargin;
            _light.Cover(this, _model.BoxLeft - margin, _model.BoxTop - margin, _model.BoxRight + margin, _model.BoxBottom + margin);
        }

        private void ForgetObjects()
        {
            _glow = null;
            _ink = null;
            _paycheck = null;
            _sold = null;
            _more = null;
            _totalLabel = null;
            _total = null;
            Array.Clear(_names, 0, Rows);
            Array.Clear(_counts, 0, Rows);
            Array.Clear(_values, 0, Rows);
            Array.Clear(_uncredited, 0, Rows);
        }
    }
}
