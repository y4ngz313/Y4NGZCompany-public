using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI.Themes.Hairline;
using M = Y4NGZUI.Themes.Immersive.VisorRoundEndPageModel;
using T = Y4NGZUI.Themes.Immersive.VisorRoundEndTable;
using W = Y4NGZUI.Themes.Immersive.VisorRoundEndPageText;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The frame round-end page: the report, fines and XP blocks of the one <see cref="VisorRoundEndPageModel"/> drawn
    /// as ink on the glass, under one root on <see cref="ImmersiveFrame.Plane"/> with a nested canvas. The root's group
    /// is free of the HUD root's gate and takes the round-end glass gate (<see cref="VisorFrameGlassBend.GateAlpha"/>)
    /// while a block shows; each block's group takes the model's block alpha. The round-end attachments
    /// (<see cref="VisorFrameRoundEndAttachment"/>) feed the model, join the page when they build and leave it at
    /// dispose; the page's objects exist while one is joined, and go with the frame's layer until one builds again.
    /// <para><b>Frame work.</b> A driver on the root runs only while the model runs (a block armed or shown). Each frame it
    /// reads the stock page of each armed or shown panel, polls each distinct source of a panel whose page or block shows,
    /// mirrors the report's notes, holds the stock leaves of each panel whose page shows, counts the tokens Y4NGZUpgrades'
    /// token strip grants (<see cref="VisorRoundEndTokenStrip.Current"/>), steps the model and writes only what changed. It
    /// allocates nothing but the objects a newly shown text or mark needs once.</para>
    /// <para><b>Round life.</b> A report is live from a fill that ran (<see cref="OnReportFilled"/>, which starts a new
    /// report) until <see cref="EndRound"/>, which ends the page and empties the model whoever holds the slots.</para>
    /// </summary>
    internal sealed class VisorFrameRoundEndPage : IVisorHudLightMember
    {
        private const int Panels = 3;
        private const int Report = (int)HudRoundEndPanel.Report, Fines = (int)HudRoundEndPanel.Fines, Xp = (int)HudRoundEndPanel.XpRank;

        private static readonly string[] BlockNames = { "Report", "Fines", "Xp" };

        private static readonly string[] TickParts =
        {
            ImmersiveThemePackage.ChargeTick0, ImmersiveThemePackage.ChargeTick1, ImmersiveThemePackage.ChargeTick2,
            ImmersiveThemePackage.ChargeTick3, ImmersiveThemePackage.ChargeTick4, ImmersiveThemePackage.ChargeTick5,
            ImmersiveThemePackage.ChargeTick6, ImmersiveThemePackage.ChargeTick7, ImmersiveThemePackage.ChargeTick8,
            ImmersiveThemePackage.ChargeTick9,
        };

        private static readonly VisorFrameRoundEndPage Page = new VisorFrameRoundEndPage();

        private readonly VisorRoundEndPageModel _model = new VisorRoundEndPageModel();
        private readonly List<VisorFrameRoundEndAttachment> _joined = new List<VisorFrameRoundEndAttachment>(Panels);
        private readonly VisorFrameRoundEndAttachment[] _panels = new VisorFrameRoundEndAttachment[Panels];
        private readonly VisorFrameStrokes[] _strokes = { new VisorFrameStrokes(), new VisorFrameStrokes(), new VisorFrameStrokes() };
        private readonly RectTransform[] _blocks = new RectTransform[Panels];
        private readonly RectTransform[] _texts = new RectTransform[Panels];
        private readonly CanvasGroup[] _blockGroups = new CanvasGroup[Panels];
        private readonly VisorFrameInk[] _glows = new VisorFrameInk[Panels];
        private readonly VisorFrameInk[] _inks = new VisorFrameInk[Panels];
        private readonly VisorFrameMeshPair[] _marks = new VisorFrameMeshPair[M.MarkCount];
        private readonly VisorMeshGroup[] _markGroups = new VisorMeshGroup[M.MarkCount]; // kept while a panel is joined
        private readonly bool[] _markBig = new bool[M.MarkCount];
        private readonly Action _onLayerDestroying;
        private VisorFrameLabel[] _labels = new VisorFrameLabel[M.CellBase];
        private float[] _labelCaps = new float[M.CellBase];
        private VisorFrameLabel[] _spares = new VisorFrameLabel[M.CellBase]; // a slot's label at its other cap
        private float[] _spareCaps = new float[M.CellBase];
        private VisorMeshPart _bigPart, _smallPart;
        private VisorFrameBounds _bigInk, _smallInk;
        private VisorMeshGroup _tickGroup;
        private bool _partsRead;
        private RectTransform _root;
        private CanvasGroup _group;
        private Driver _driver;
        private TMP_FontAsset _font;
        private VisorFrameMeshPair _ticks;
        private VisorHudLight _light;
        private int _drawnVersion = -1, _drawnStrokes = -1, _drawnRows, _tokenCount;
        private string _tokenText;
        private bool _covered, _reportLive;
        private float _coverLeft, _coverTop, _coverRight, _coverBottom;

        private VisorFrameRoundEndPage()
        {
            _onLayerDestroying = Drop;
        }

        /// <summary>The page's one model, fed by the round-end attachments' feeds.</summary>
        internal static VisorRoundEndPageModel Model => Page._model;

        /// <summary>An attachment built (made, or rebuilt with the layer): its panel's block draws on the page, built if needed.</summary>
        internal static void Join(VisorFrameRoundEndAttachment attachment) => Page.JoinCore(attachment);

        /// <summary>An attachment went: the page draws without it, and goes with the last one.</summary>
        internal static void Leave(VisorFrameRoundEndAttachment attachment) => Page.LeaveCore(attachment);

        /// <summary>The model may run now (an arm): the driver steps it from this frame.</summary>
        internal static void Wake() => Page.SyncDriver();

        /// <summary>A report was filled and has not ended (<see cref="EndRound"/>): a block attached now arms.</summary>
        internal static bool ReportLive => Page._reportLive;

        /// <summary>The round is over or the next one ends: the page ends at once, the model forgets every field and no report is live.</summary>
        internal static void EndRound()
        {
            VisorFrameRoundEndPage page = Page;
            page._reportLive = false;
            page._model.EndAtOnce();
            page.Redraw();
            page.SyncDriver();
        }

        /// <summary>
        /// A report's fill, before Y4NGZUI's source reads it: the page ends at once and empties, each block a Show cue
        /// already armed stays armed, every feed replays its source as it stands (<see cref="VisorRoundEndPageFeed.Restart"/>),
        /// and the report is live. Whichever order the owners' fill postfixes run in, each source's read of the new report
        /// reaches the model in this fill.
        /// </summary>
        internal static void OnReportFilled()
        {
            VisorFrameRoundEndPage page = Page;
            VisorRoundEndPageModel model = page._model;
            bool report = model.Reads(HudRoundEndPanel.Report);
            bool fines = model.Reads(HudRoundEndPanel.Fines);
            bool xp = model.Reads(HudRoundEndPanel.XpRank);
            model.EndAtOnce();
            for (int i = 0; i < page._joined.Count; i++)
            {
                VisorFrameRoundEndAttachment attachment = page._joined[i];
                int p = (int)attachment.Panel;
                attachment.Feed.Restart(p == Report ? report : p == Fines ? fines : xp);
            }

            page._reportLive = true;
            page.Redraw();
            page.SyncDriver();
        }

        /// <summary>The alpha the page's ink shows at: its group's; 0 without objects.</summary>
        public float LightAlpha => _group != null ? _group.alpha : 0f;

        /// <summary>The light came or went: every text, stroke and mark takes its material, and the light the page's box.</summary>
        public void UseLight(VisorHudLight light)
        {
            _light = light;
            if ((object)_root == null)
                return;

            for (int i = 0; i < _labels.Length; i++)
            {
                _labels[i]?.UseLight(light);
                _spares[i]?.UseLight(light);
            }

            Material material = light != null ? light.GraphicMaterial : null;
            for (int p = 0; p < Panels; p++)
            {
                if (_inks[p] != null)
                    _inks[p].material = material;
            }

            for (int m = 0; m < _marks.Length; m++)
                _marks[m]?.UseLight(light);
            _ticks?.UseLight(light);
            _covered = false;
            Cover();
        }

        private void JoinCore(VisorFrameRoundEndAttachment attachment)
        {
            if (attachment?.Feed == null)
                return;
            if (!_joined.Contains(attachment))
                _joined.Add(attachment);
            _panels[(int)attachment.Panel] = attachment;

            if ((object)_root != null && _root == null)
                Drop();
            if ((object)_root == null)
                Build();
            Redraw();
            SyncDriver();
        }

        private void LeaveCore(VisorFrameRoundEndAttachment attachment)
        {
            if (!_joined.Remove(attachment))
                return;

            int panel = (int)attachment.Panel;
            if (ReferenceEquals(_panels[panel], attachment))
            {
                _panels[panel] = null;
                for (int i = 0; i < _joined.Count; i++)
                {
                    if ((int)_joined[i].Panel == panel)
                        _panels[panel] = _joined[i];
                }
            }

            if (_joined.Count == 0)
            {
                Drop();
                ForgetParts();
                return;
            }

            Redraw();
            SyncDriver();
        }

        private void Build()
        {
            RectTransform plane = ImmersiveFrame.Plane;
            if (plane == null)
                return;

            _font = VisorFrameRoundEndAttachment.FrameFont();
            _root = HairlineChrome.CreateRect(plane, "RoundEndPage");
            _group = NewGroup(_root);
            VisorFrameGlassBend.FreeOfRootGate(_group);
            _root.gameObject.AddComponent<Canvas>();
            _model.SetAdvance(VisorFontRuler.AdvancePerCap(_root, _font, T.LabelCap, ImmersiveStyle.DefaultAdvancePerCap));

            // A block's children back to front: the glow, the marks' under graphics, the texts, the marks' lights, the ink.
            for (int p = 0; p < Panels; p++)
            {
                RectTransform block = HairlineChrome.CreateRect(_root, BlockNames[p]);
                _blocks[p] = block;
                _blockGroups[p] = NewGroup(block);
                _glows[p] = VisorFrameInk.Create(block, "RulesGlow", _strokes[p], true);
                _texts[p] = HairlineChrome.CreateRect(block, "Texts");
                _inks[p] = VisorFrameInk.Create(block, "RulesInk", _strokes[p], false);
            }

            ReadParts();
            if (_tickGroup != null)
            {
                _ticks = VisorFrameMeshPair.Create(_blocks[Report], "Ticks", _tickGroup);
                _ticks.Under.transform.SetSiblingIndex(1);
                Enable(_ticks, false);
                RaiseInk(Report);
            }

            _driver = _root.gameObject.AddComponent<Driver>();
            _driver.Owner = this;
            _driver.enabled = false;
            _drawnVersion = _drawnStrokes = -1;
            _drawnRows = 0;
            _covered = false;
            ImmersiveFrame.LayerDestroying += _onLayerDestroying;
            VisorHudLight.Join(this);
        }

        // The page's objects go (the last panel left, or the layer goes); the model and the parts stay.
        private void Drop()
        {
            if ((object)_root == null)
                return;

            ImmersiveFrame.LayerDestroying -= _onLayerDestroying;
            VisorHudLight.Leave(this);
            if (_root != null)
                UnityEngine.Object.DestroyImmediate(_root.gameObject);
            _root = null;
            _group = null;
            _driver = null;
            _ticks = null;
            _light = null;
            Array.Clear(_blocks, 0, Panels);
            Array.Clear(_texts, 0, Panels);
            Array.Clear(_blockGroups, 0, Panels);
            Array.Clear(_glows, 0, Panels);
            Array.Clear(_inks, 0, Panels);
            Array.Clear(_marks, 0, _marks.Length);
            Array.Clear(_labels, 0, _labels.Length);
            Array.Clear(_spares, 0, _spares.Length);
        }

        // The mesh parts and their groups, read once while a panel is joined.
        private void ReadParts()
        {
            if (_partsRead)
                return;
            _partsRead = true;

            var ticks = new VisorMeshPart[TickParts.Length];
            bool all = true;
            for (int i = 0; i < ticks.Length; i++)
            {
                ticks[i] = ImmersiveThemePackage.Part(TickParts[i]);
                all &= ticks[i] != null;
            }

            _tickGroup = all ? new VisorMeshGroup(ticks) : null;
            _bigPart = ImmersiveThemePackage.Part(ImmersiveThemePackage.WarningTriangle);
            _smallPart = ImmersiveThemePackage.Part(ImmersiveThemePackage.WarningTriangleSmall);
            if (_bigPart != null)
                _bigInk = VisorFrameBounds.Of(_bigPart, VisorMeshPart.InkBand);
            if (_smallPart != null)
                _smallInk = VisorFrameBounds.Of(_smallPart, VisorMeshPart.InkBand);
        }

        private void ForgetParts()
        {
            _partsRead = false;
            _tickGroup = null;
            _bigPart = _smallPart = null;
            Array.Clear(_markGroups, 0, _markGroups.Length);
        }

        // One frame while the model runs.
        private void Tick()
        {
            VisorHudLight.Follow();
            VisorRoundEndPageModel model = _model;
            if (!model.Running)
            {
                Redraw();
                SyncDriver();
                return;
            }

            bool report = StockShows(Report), fines = StockShows(Fines), xp = StockShows(Xp);
            IHudRoundEndSource a = PolledSource(Report, report), b = PolledSource(Fines, fines), c = PolledSource(Xp, xp);
            a?.Poll();
            if (b != null && !ReferenceEquals(b, a))
                b.Poll();
            if (c != null && !ReferenceEquals(c, a) && !ReferenceEquals(c, b))
                c.Poll();

            if (model.Reads(HudRoundEndPanel.Report))
                _panels[Report]?.Feed.MirrorNotes();
            if (report)
                _panels[Report].HoldStock();
            if (fines)
                _panels[Fines].HoldStock();
            if (xp)
                _panels[Xp].HoldStock();

            model.SetTokens(Tokens());
            model.Step(Time.unscaledTime, report, fines, xp);
            Redraw();
        }

        // The panel's stock page shows; read only while its block is armed or shown.
        private bool StockShows(int panel)
        {
            VisorFrameRoundEndAttachment attachment = _panels[panel];
            return attachment != null && _model.Reads((HudRoundEndPanel)panel) && attachment.StockShows();
        }

        private IHudRoundEndSource PolledSource(int panel, bool pageShows) =>
            pageShows || _model.Shows((HudRoundEndPanel)panel) ? _panels[panel]?.Feed.Source : null;

        // The tokens the token strip grants: its counter's count while the strip is active, else 0; the counter's text is
        // read again only when it changes.
        private int Tokens()
        {
            VisorRoundEndTokenStrip strip = VisorRoundEndTokenStrip.Current;
            TMP_Text counter = strip?.Counter;
            if (counter == null || !strip.Root.gameObject.activeInHierarchy)
                return 0;
            string text = counter.text;
            if (!ReferenceEquals(text, _tokenText))
            {
                _tokenText = text;
                _tokenCount = W.Tokens(text);
            }

            return _tokenCount;
        }

        private void SyncDriver()
        {
            if ((object)_driver == null)
                return;
            bool running = _model.Running;
            if (_driver.enabled != running)
                _driver.enabled = running;
        }

        private void Redraw()
        {
            if ((object)_root == null)
                return;

            VisorRoundEndPageModel model = _model;
            if (model.Version != _drawnVersion)
            {
                _drawnVersion = model.Version;
                DrawTexts(model);
                DrawMarks(model);
                DrawTicks(model);
            }

            if (model.StrokesVersion != _drawnStrokes)
            {
                _drawnStrokes = model.StrokesVersion;
                DrawStrokes(model);
            }

            SetAlpha(_group, model.Present ? VisorFrameGlassBend.GateAlpha : 0f);
            for (int p = 0; p < Panels; p++)
                SetAlpha(_blockGroups[p], model.BlockAlpha((HudRoundEndPanel)p));
            Cover();
        }

        private void DrawTexts(VisorRoundEndPageModel model)
        {
            EnsureLabels(model.LabelCount);
            for (int s = 0; s < M.Crew0; s++)
                DrawLabel(model, s);

            // The rows shown now and the ones shown last time, so a row that went hides.
            int rows = Math.Min(Math.Max(model.ShownRows, _drawnRows), T.RowBound);
            for (int r = 0; r < rows; r++)
            {
                int first = M.CrewName(r);
                for (int k = 0; k < M.CrewSlots; k++)
                    DrawLabel(model, first + k);
            }

            _drawnRows = model.ShownRows;
            for (int s = M.CellBase; s < model.LabelCount; s++)
                DrawLabel(model, s);
        }

        // A slot's printed text; the counter's characters go to its label as they are.
        private void DrawLabel(VisorRoundEndPageModel model, int slot)
        {
            bool counter = slot == M.XpCounter;
            string text = counter ? null : model.Text(slot);
            int length = counter ? model.Printed(slot) : text.Length;
            if (length == 0)
            {
                _labels[slot]?.Show(false);
                return;
            }

            VisorFrameLabel label = LabelFor(model, slot);
            if (counter)
                label.SetText(model.CounterChars, length);
            else
                label.SetText(text);
            label.SetSpacing(model.Spacing(slot));
            label.SetLevel(model.Level(slot));
            label.SetColour(model.Warn(slot) ? ImmersiveStyle.Warning : ImmersiveStyle.Frame);
            VisorFrameGlassBend.Place(label, model.X(slot), model.Y(slot));
            label.Show(true);
        }

        // The slot's label at its cap now; a slot whose cap changes (a crew note between the note and label caps) keeps its
        // label at the other cap as a spare.
        private VisorFrameLabel LabelFor(VisorRoundEndPageModel model, int slot)
        {
            float cap = model.Cap(slot);
            VisorFrameLabel label = _labels[slot];
            if (label != null && _labelCaps[slot] == cap)
                return label;

            VisorFrameLabel next = null;
            if (_spares[slot] != null && _spareCaps[slot] == cap)
            {
                next = _spares[slot];
                _spares[slot] = null;
            }

            if (label != null)
            {
                label.Show(false);
                if (_spares[slot] == null)
                {
                    _spares[slot] = label;
                    _spareCaps[slot] = _labelCaps[slot];
                }
            }

            if (next == null)
            {
                Transform parent = _texts[(int)M.Block(slot)];
                next = new VisorFrameLabel(parent, "Text", _font, cap, model.Level(slot), TextAlignmentOptions.BaselineLeft, ImmersiveStyle.Frame);
                next.UseLight(_light);
            }

            _labels[slot] = next;
            _labelCaps[slot] = cap;
            return next;
        }

        private void EnsureLabels(int count)
        {
            if (_labels.Length >= count)
                return;
            Array.Resize(ref _labels, count);
            Array.Resize(ref _labelCaps, count);
            Array.Resize(ref _spares, count);
            Array.Resize(ref _spareCaps, count);
        }

        // Each warning triangle with its ink's bottom centre on the mark's foot, its ink as tall as the mark, sheared along
        // the bent row there.
        private void DrawMarks(VisorRoundEndPageModel model)
        {
            for (int m = 0; m < M.MarkCount; m++)
            {
                if (!model.MarkShown(m))
                {
                    if (_marks[m] != null)
                        Enable(_marks[m], false);
                    continue;
                }

                VisorRoundEndMark mark = model.Mark(m);
                VisorFrameBounds ink = mark.Big ? _bigInk : _smallInk;
                float inkHeight = ink.Bottom - ink.Top;
                VisorFrameMeshPair pair = inkHeight > 0f ? MarkPair(m, mark.Big) : null;
                if (pair == null)
                {
                    if (_marks[m] != null)
                        Enable(_marks[m], false);
                    continue;
                }

                VisorMeshPart part = mark.Big ? _bigPart : _smallPart;
                float scale = mark.Height / inkHeight;
                float footY = VisorGlassBend.Y(mark.X, mark.FootY);
                float shear = VisorGlassBend.Slope(mark.X, mark.FootY);
                float centre = scale * part.CentreX;
                pair.Place(mark.X - centre, footY - scale * ink.Bottom - shear * centre, shear, scale);
                Enable(pair, true);
            }
        }

        // Mark m's graphics over its group of the big or the small triangle; null without that part.
        private VisorFrameMeshPair MarkPair(int m, bool big)
        {
            VisorMeshGroup group = _markGroups[m];
            if (group == null || _markBig[m] != big)
            {
                VisorMeshPart part = big ? _bigPart : _smallPart;
                if (part == null)
                    return null;
                group = new VisorMeshGroup(part);
                _markGroups[m] = group;
                _markBig[m] = big;
            }

            VisorFrameMeshPair pair = _marks[m];
            if (pair != null && ReferenceEquals(pair.Group, group))
                return pair;
            if (pair != null)
            {
                UnityEngine.Object.DestroyImmediate(pair.Under.gameObject);
                UnityEngine.Object.DestroyImmediate(pair.Light.gameObject);
            }

            int block = (int)M.MarkBlock(m);
            pair = VisorFrameMeshPair.Create(_blocks[block], "Mark", group);
            pair.Under.transform.SetSiblingIndex(1);
            pair.UseLight(_light);
            _marks[m] = pair;
            RaiseInk(block);
            return pair;
        }

        // The collected ticks: tick 0's foot centre on the model's point, the ten sheared along the bent row's chord.
        private void DrawTicks(VisorRoundEndPageModel model)
        {
            VisorFrameMeshPair ticks = _ticks;
            if (ticks == null)
                return;
            bool shown = model.TicksShown;
            Enable(ticks, shown);
            if (!shown)
                return;

            float x = model.TicksX, y = model.TicksY;
            float span = (T.Ticks - 1) * VisorFrameHotbarBars.TickPitch;
            float footY = VisorGlassBend.Y(x, y);
            ticks.Place(x, footY, (VisorGlassBend.Y(x + span, y) - footY) / span);

            int lit = model.TicksLit;
            bool levels = false;
            for (int i = 0; i < T.Ticks; i++)
                levels |= _tickGroup.SetLevel(i, i < lit ? T.TickLit : T.TickUnlit);
            if (levels)
            {
                ticks.Under.SetVerticesDirty();
                ticks.Light.SetVerticesDirty();
            }
        }

        private void DrawStrokes(VisorRoundEndPageModel model)
        {
            for (int p = 0; p < Panels; p++)
                _strokes[p].Clear();

            for (int r = 0; r < M.RuleCount; r++)
            {
                if (!model.RuleShown(r))
                    continue;
                VisorRoundEndRule rule = model.Rule(r);
                VisorFrameGlassBend.Rule(_strokes[(int)M.RuleBlock(r)], rule.X0, rule.X1, rule.Y, rule.Level, rule.Width, ImmersiveStyle.Frame);
            }

            for (int s = 0; s < M.StripCount; s++)
            {
                if (!model.StripShown(s))
                    continue;
                VisorRoundEndStrip strip = model.Strip(s);
                VisorFrameStrokes strokes = _strokes[(int)M.StripBlock(s)];
                strokes.Begin();
                for (int i = 0; i < strip.Count; i++)
                {
                    VisorRoundEndPoint point = model.Point(strip.First + i);
                    strokes.Point(point.X, point.Y, point.Level);
                }

                strokes.End(strip.Width, strip.Closed, ImmersiveStyle.Frame);
            }

            for (int p = 0; p < Panels; p++)
            {
                _glows[p].SetVerticesDirty();
                _inks[p].SetVerticesDirty();
            }
        }

        // The model's box to the light, when it moved.
        private void Cover()
        {
            if ((object)_light == null)
                return;
            VisorRoundEndPageModel model = _model;
            float left = model.CoverLeft, top = model.CoverTop, right = model.CoverRight, bottom = model.CoverBottom;
            if (_covered && left == _coverLeft && top == _coverTop && right == _coverRight && bottom == _coverBottom)
                return;
            _covered = true;
            _coverLeft = left;
            _coverTop = top;
            _coverRight = right;
            _coverBottom = bottom;
            _light.Cover(this, left, top, right, bottom);
        }

        // A block's mark and tick lights, then its ink, back on top after a mark's graphics were added.
        private void RaiseInk(int block)
        {
            for (int m = 0; m < _marks.Length; m++)
            {
                if (_marks[m] != null && (int)M.MarkBlock(m) == block)
                    _marks[m].Light.transform.SetAsLastSibling();
            }

            if (block == Report && _ticks != null)
                _ticks.Light.transform.SetAsLastSibling();
            _inks[block].transform.SetAsLastSibling();
        }

        private static CanvasGroup NewGroup(RectTransform rect)
        {
            CanvasGroup group = rect.gameObject.AddComponent<CanvasGroup>();
            group.interactable = false;
            group.blocksRaycasts = false;
            group.alpha = 0f;
            return group;
        }

        private static void SetAlpha(CanvasGroup group, float alpha)
        {
            if (group.alpha != alpha)
                group.alpha = alpha;
        }

        private static void Enable(VisorFrameMeshPair pair, bool on)
        {
            if (pair.Under.enabled == on)
                return;
            pair.Under.enabled = on;
            pair.Light.enabled = on;
        }

        // Steps the page once a frame, after the animators; enabled only while the model runs.
        private sealed class Driver : MonoBehaviour
        {
            internal VisorFrameRoundEndPage Owner;

            private void LateUpdate() => Owner?.Tick();
        }
    }
}
