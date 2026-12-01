using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI.Themes.Hairline;
using Y4NGZUI.Themes.Shared;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// <see cref="HudSurface.ControlTips"/> on the Immersive frame. The combat reticle's root gets the visor's reticle
    /// (<see cref="VisorFrameReticleAttachment"/>); the prompt overlay's host gets Hairline's ControlTips prefab with its
    /// lines and cursor hidden, the tip lines and the cursor drawn on the glass instead
    /// (<see cref="VisorFrameControlTipsAttachment"/>); any other root keeps its own view. The two attachments share one
    /// <see cref="VisorCrosshairReach"/>: the reticle's rest reach, which the cursor marks place themselves by.
    /// </summary>
    [ImmersiveSurface(HudSurface.ControlTips)]
    internal sealed class VisorFrameControlTipsRenderer : VisorFrameRenderer
    {
        private readonly List<VisorFrameAttachment> _attachments = new List<VisorFrameAttachment>(2);
        private readonly VisorCrosshairReach _reach = new VisorCrosshairReach();
        private readonly HairlineControlTipsRenderer _hairline = new HairlineControlTipsRenderer(ThemeBundlePrefabAssets.Instance);

        internal override bool HasLiveAttachment => VisorFrameAttachment.AnyLive(_attachments);

        public override HudSurfaceAttachment Attach(Transform root)
        {
            bool reticleRoot = root != null && root.GetComponent<CombatReticleHud>() != null;
            switch (PromptPresentationPolicy.RootView(reticleRoot, Y4ngzPromptOverlay.IsPromptHost(root)))
            {
                case ControlTipsRootView.Reticle:
                    return VisorFrameAttachment.Open(new VisorFrameReticleAttachment(_reach), root, _attachments);
                case ControlTipsRootView.Prompt:
                    return OpenPrompt(root);
                default:
                    return null;
            }
        }

        // Without Hairline's prefab under it the glass lines would double the overlay's own column: nothing is attached.
        private HudSurfaceAttachment OpenPrompt(Transform root)
        {
            var attachment = new VisorFrameControlTipsAttachment(_hairline, _reach);
            HudSurfaceAttachment opened = VisorFrameAttachment.Open(attachment, root, _attachments);
            if (opened == null || attachment.Bound)
                return opened;

            opened.Dispose();
            return null;
        }
    }

    /// <summary>
    /// The frame's control tips (<see cref="IHudControlTipsView"/> and <see cref="IVisorTipRows"/>, fed by the prompt
    /// overlay's replay as Hairline's ControlTips prefab is): every view call goes on to Hairline's prefab, whose cursor
    /// (ring, tip text and hold ring) is kept hidden, given hidden as it attaches and at every replay, while the prefab's
    /// <c>Lines</c> node stays hidden under <see cref="VisorTipLinesHold"/>, taken again once a frame when the start of a
    /// round dropped it. The tips draw on the glass as <see cref="VisorTipColumn"/> lays them out at the visor's lower
    /// right: each label and picture text in a pooled <see cref="VisorFrameLabel"/> of its cap and alignment, every
    /// picture's quads in one
    /// <see cref="VisorTipSheetGraphic"/> under them. The column is laid out again only when the rows, the cursor rule or
    /// the sheet changed, and written again only when its layout moved. While the cursor shows a tip text, the row flagged
    /// as that tip is left out; otherwise it is the top row. Without the sheet each row is its plain line; a sheet
    /// destroyed while rows are up redraws them so at the next draw or frame, and the next build asks the bundle
    /// again. The attachment ignores the HUD root's fade: its one group alpha is <see cref="VisorTipColumn.GroupAlpha"/>,
    /// the ControlTips prefab layer's alpha (<see cref="Y4ngzPromptOverlay.TipsLayerAlpha"/>, the gate Hairline's tips hide
    /// and show by) times the HUD opacity of the overlay's two fades as the Idle Fade "Control tips" row shows them
    /// (<see cref="ControlTipIdle"/>, stepped once a frame on the overlay's quiet time, woken when the column's rows change
    /// and cleared by each build). The cursor's ring, hold and tip row draw on Under as <see cref="VisorCrosshairCursor"/>,
    /// from the replay's cursor state and hold fill, the row the column leaves out as the tip, and the reticle's rest reach.
    /// </summary>
    internal sealed class VisorFrameControlTipsAttachment : VisorFrameAttachment, IHudControlTipsView, IVisorTipRows, IVisorInkUser
    {
        private const int LineCount = HudPrefabContract.ControlTipsPath.LineCount;
        private const string SheetName = "hud-sprites";

        private readonly HairlineControlTipsRenderer _hairline;
        private readonly VisorTextWidth _measure;
        private readonly VisorTipColumn _column = new VisorTipColumn();
        private readonly ControlTipIdle _idleRow = new ControlTipIdle();
        private readonly ControlTipRow[] _rows = new ControlTipRow[LineCount];
        private readonly VisorCrosshairCursor _crosshair;
        private readonly List<TextSlot> _slots = new List<TextSlot>(2 * VisorTipsTable.MaxRows);
        private readonly List<TextSlot> _rulers = new List<TextSlot>(2);
        private IHudControlTipsView _view;
        private Transform _instance;
        private CanvasGroup _lines;
        private RectTransform _root;
        private TMP_FontAsset _font;
        private VisorTipSheetGraphic _pictures;
        private VisorHudLight _light;
        private VisorInk _visorInk;
        private string _ellipsis = "...";
        private int _count;
        private float _entrance;
        private float _idle;
        private float _quiet;
        private PromptCursorState _cursorState;
        private bool _cursorShown;
        private bool _sheet;
        private bool _due; // the rows or the cursor rule changed since the column was laid out
        private int _drawnVersion = -1;
        private int _pass;
        private bool _released;

        internal VisorFrameControlTipsAttachment(HairlineControlTipsRenderer hairline, VisorCrosshairReach reach)
            : base("VisorFrameControlTips")
        {
            _hairline = hairline;
            _measure = Measure;
            _crosshair = new VisorCrosshairCursor(reach);
        }

        /// <summary>True once Hairline's prefab attached under the prompt host.</summary>
        internal bool Bound => _view != null;

        public void SetLine(int index, string text, float alpha, bool active) => _view?.SetLine(index, text, alpha, active);

        /// <summary>The replay's rows, copied when they differ from the last, its two fades, the overlay's quiet time and the cursor's state.</summary>
        public void SetRows(ControlTipRow[] rows, int count, float entrance, float idle, float quiet, PromptCursorState cursor)
        {
            _entrance = entrance;
            _idle = idle;
            _quiet = quiet;
            _cursorState = cursor;
            count = rows == null ? 0 : Math.Max(0, Math.Min(count, Math.Min(rows.Length, LineCount)));
            if (count == _count && SameRows(rows, count))
                return;

            for (int i = 0; i < count; i++)
                _rows[i] = rows[i];
            _count = count;
            _due = true;
        }

        /// <summary>The replay's last call: Hairline's cursor stays hidden, and the column draws what the replay brought; the cursor marks draw it in this frame's <see cref="Tick"/>.</summary>
        public void SetCursor(bool visible, Vector2 point, float hold, string text)
        {
            _view?.SetCursor(false, point, 0f, string.Empty);
            _crosshair.Set(_cursorState, hold);
            bool shown = visible && !string.IsNullOrWhiteSpace(text);
            if (shown != _cursorShown)
            {
                _cursorShown = shown;
                _due = true;
            }

            Draw();
            WriteAlpha(0f);
        }

        public int LineRows(int index) => _view != null ? _view.LineRows(index) : 0;

        /// <summary>Re-hides the stock view and the prefab's lines after anything raised them.</summary>
        public override void Refresh()
        {
            base.Refresh();
            HoldLines();
        }

        public override void UseLight(VisorHudLight light)
        {
            _light = light;
            _crosshair.UseLight(light);
            if (!Built)
            {
                _crosshair.Drop();
                return;
            }

            _pictures.UseLight(light);
            for (int i = 0; i < _slots.Count; i++)
                _slots[i].Label.UseLight(light);
            ReportBox();
        }

        protected override HudSurfaceAttachment ClaimStock(Transform stockRoot)
        {
            HudSurfaceAttachment prefab = _hairline.Attach(stockRoot);
            _view = prefab as IHudControlTipsView;
            if (_view != null)
            {
                // The prefab renderer appends each instance to its host, and Hairline resolves its cursor as it attaches.
                RectTransform cursor = HairlineControlTipsRenderer.PromptCursor;
                _instance = cursor != null ? cursor.parent : null;
                HoldLines();
                _view.SetCursor(false, Vector2.zero, 0f, string.Empty);
            }

            return prefab;
        }

        protected override void Build(RectTransform root)
        {
            _root = root;
            _font = Font();
            _ellipsis = _font != null && _font.HasCharacter('\u2026', true, true) ? "\u2026" : "...";
            Group.ignoreParentGroups = true;
            _slots.Clear();
            _rulers.Clear();
            UiThemeBundle.TryGetSprite(HudTheme.Immersive, SheetName, out Sprite sheet);
            _pictures = VisorTipSheetGraphic.Create(root, "Pictures", sheet, VisorTipColumn.PictureTint);
            _crosshair.Build(_font, sheet);
            root.gameObject.AddComponent<Driver>().Owner = this;
            _due = true;
            _column.Reset();
            _idleRow.Clear();
            _drawnVersion = -1;
            Draw();
            WriteAlpha(0f);
        }

        protected override void ReleaseOtherStock()
        {
            _released = true;
            _crosshair.Drop();
            CanvasGroup lines = _lines;
            _lines = null;
            if ((object)lines != null)
                HudSuppressionRegistry.Release(lines, VisorTipLinesHold.Holder);
        }

        // Once a frame, after the replay (the driver runs after PlayerControllerB's LateUpdate, where the replay runs): the
        // Lines hold taken again when something dropped it (none once released, which clears _lines), the rows drawn again
        // when the sheet went, the cursor marks' one step, and the group's alpha after the frame's time.
        private void Tick()
        {
            VisorHudLight.Follow();
            VisorTipLinesHold.Keep(_lines);
            Draw();
            _crosshair.Draw();
            WriteAlpha(Time.unscaledDeltaTime);
        }

        // Lays the column and the cursor's tip row out again when the rows, the cursor rule or the sheet changed, and writes
        // the column's texts, its pictures and the light's cover when its layout moved, all in this call. A changed set is
        // the column's own activity for the Idle Fade row.
        private void Draw()
        {
            if (!Built)
                return;

            bool sheet = _pictures.HasSheet;
            if (_due || sheet != _sheet)
            {
                _due = false;
                _sheet = sheet;
                bool tip = _cursorShown && _count > 0 && _rows[0].Cursor;
                int start = tip ? 1 : 0;
                if (_column.Set(_rows, start, _count - start, _measure, _ellipsis, sheet))
                    _idleRow.Wake();
                _crosshair.SetTip(_rows, tip, _measure, _ellipsis, sheet);
            }

            if (_column.Version == _drawnVersion)
                return;

            _drawnVersion = _column.Version;
            _pass++;
            for (int i = 0; i < _column.Count; i++)
            {
                ref readonly VisorTipRow row = ref _column.Row(i);
                if (row.Label.Text.Length > 0)
                    Write(in row.Label);
                if (row.HasPicture && row.Picture.Text.Text != null)
                    Write(in row.Picture.Text);
            }

            for (int i = 0; i < _slots.Count; i++)
            {
                if (_slots[i].Pass != _pass)
                    _slots[i].Label.Show(false);
            }

            _pictures.Draw(_column);
            ReportBox();
        }

        // One text in the first label of its cap and alignment this draw has not used, made when there is none.
        private void Write(in VisorTipText text)
        {
            TextSlot slot = SlotFor(text.Cap, text.Align);
            slot.Pass = _pass;
            VisorFrameLabel label = slot.Label;
            label.SetText(text.Text);
            label.SetSpacing(text.Spacing);
            label.SetLevel(text.Level);
            label.Place(text.X, text.Y, text.Slope, 0f);
            label.Show(true);
        }

        private TextSlot SlotFor(float cap, VisorAlign align)
        {
            for (int i = 0; i < _slots.Count; i++)
            {
                TextSlot slot = _slots[i];
                if (slot.Pass != _pass && slot.Cap == cap && slot.Align == align)
                    return slot;
            }

            var made = new TextSlot(Label("Text", cap, align), cap, align);
            made.Label.UseLight(_light);
            _slots.Add(made);
            return made;
        }

        private float Measure(string text, in VisorText style)
        {
            VisorFrameLabel ruler = RulerFor(style.Cap);
            ruler.SetSpacing(style.Spacing);
            ruler.SetText(text);
            return ruler.Measure();
        }

        private VisorFrameLabel RulerFor(float cap)
        {
            for (int i = 0; i < _rulers.Count; i++)
            {
                if (_rulers[i].Cap == cap)
                    return _rulers[i].Label;
            }

            var ruler = new TextSlot(Label("Ruler", cap, VisorAlign.Left), cap, VisorAlign.Left);
            ruler.Label.Show(false);
            _rulers.Add(ruler);
            return ruler.Label;
        }

        private VisorFrameLabel Label(string name, float cap, VisorAlign align) =>
            VisorPaint.Label(_root, _font, new VisorText { Text = name, Cap = cap, Align = align, Colour = ImmersiveStyle.Frame });

        // The rows that are up: the ink's box (the column's own, no margin) while the group shows, and the light's cover, the
        // same grown by the margin; with no rows both are empty.
        private void ReportBox()
        {
            if (!Built)
            {
                _visorInk?.Clear(this);
                return;
            }

            if (_visorInk != null)
            {
                if (Shows && _column.Ink(out float inkLeft, out float inkTop, out float inkRight, out float inkBottom))
                    _visorInk.Report(this, inkLeft, inkTop, inkRight, inkBottom);
                else
                    _visorInk.Clear(this);
            }

            if (_light != null)
            {
                _column.Bounds(out float left, out float top, out float right, out float bottom);
                _light.Cover(this, left, top, right, bottom);
            }
        }

        public void UseInk(VisorInk ink)
        {
            if (!ReferenceEquals(ink, _visorInk))
                _visorInk?.Clear(this);
            _visorInk = ink;
            ReportBox();
        }

        protected override void ShowsChanged() => ReportBox();

        // The group's alpha after <delta> unscaled seconds of the Idle Fade row's quiet time: the frame's time from Tick, 0
        // from a replay or a build, which only take what they changed.
        private void WriteAlpha(float delta)
        {
            float layer = Y4ngzPromptOverlay.TipsLayerAlpha();
            _idleRow.Step(delta, _quiet, layer, _column.Count);
            SetGroupAlpha(VisorTipColumn.GroupAlpha(layer, _entrance, _idle, _idleRow));
        }

        // The prefab instance's Lines node, held hidden through a group of its own (added once when it has none).
        private void HoldLines()
        {
            if (_released)
                return;
            if (_lines == null)
            {
                Transform node = _instance != null ? _instance.Find(HudPrefabContract.ControlTipsPath.Lines) : null;
                if (node == null)
                    return;
                CanvasGroup group = node.GetComponent<CanvasGroup>();
                _lines = group != null ? group : node.gameObject.AddComponent<CanvasGroup>();
            }

            VisorTipLinesHold.Keep(_lines);
        }

        private bool SameRows(ControlTipRow[] rows, int count)
        {
            for (int i = 0; i < count; i++)
            {
                ref readonly ControlTipRow a = ref rows[i];
                ref readonly ControlTipRow b = ref _rows[i];
                if (a.Hold != b.Hold || a.Pad != b.Pad || a.Cursor != b.Cursor || !Same(a.Label, b.Label)
                    || !Same(a.Token, b.Token) || !Same(a.Path, b.Path))
                    return false;
            }

            return true;
        }

        private static bool Same(string a, string b) => ReferenceEquals(a, b) || string.Equals(a, b, StringComparison.Ordinal);

        // A label of the column and the cap and alignment it was made for; a cap is fixed once a label is made.
        private sealed class TextSlot
        {
            internal readonly VisorFrameLabel Label;
            internal readonly float Cap;
            internal readonly VisorAlign Align;
            internal int Pass; // the draw that last wrote it

            internal TextSlot(VisorFrameLabel label, float cap, VisorAlign align)
            {
                Label = label;
                Cap = cap;
                Align = align;
            }
        }

        /// <summary>Runs the attachment's frame step from the glass root it lives on, ordered after PlayerControllerB so it follows the prompt overlay's replay.</summary>
        [DefaultExecutionOrder(10000)]
        private sealed class Driver : MonoBehaviour
        {
            internal VisorFrameControlTipsAttachment Owner;

            private void LateUpdate() => Owner?.Tick();
        }
    }
}
