using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI.Themes.Hairline;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// Draws <see cref="HudSurface.Scan"/> under the Immersive frame's glass: a marker and its labels at each scanned node,
    /// the ping's ring, and the total held on the scrap pickup line.
    /// </summary>
    [ImmersiveSurface(HudSurface.Scan)]
    internal sealed class VisorFrameScanRenderer : VisorFrameRenderer
    {
        private readonly List<VisorFrameAttachment> _attachments = new List<VisorFrameAttachment>(1);

        internal override bool HasLiveAttachment => VisorFrameAttachment.AnyLive(_attachments);

        public override HudSurfaceAttachment Attach(Transform root) =>
            VisorFrameAttachment.Open(new VisorFrameScanAttachment(), root, _attachments);
    }

    /// <summary>
    /// The scan's model view (<see cref="IScanModelView"/>): the overlay hands it the mirrored scan in the controller's
    /// LateUpdate, where the texts are written and measured (only when they changed) and <see cref="VisorScanModel"/>
    /// reveals and fades the nodes. The objects sit on <see cref="ImmersiveFrame.Under"/>: the ring, then an edges layer and
    /// an ink layer, so every dark edge and glow draws before any ink. Each slot has a holder in both, moved by its
    /// <c>anchoredPosition</c>, with three markers (one shown) and a label group (the name, the second line, a scrap's value
    /// or any other node's sub text, and the leader) with its own alpha, lifted by a rect. A <c>Canvas.willRenderCanvases</c>
    /// handler, subscribed while the model is active, takes the camera's and the glass's final pose: each node's point, the
    /// frame's ink boxes (<see cref="VisorInk"/>) and the helmet rim carried from the glass plane onto Under, and the picture's
    /// edge; the model places the labels there and the handler moves the holders, so what is tested is what is drawn this
    /// frame. While the game shows the total, it is held on the scrap pickup line (none without a live one); it fades once
    /// the game hides it and goes at once when the scan is handed back. The controller conceals the stock scan, so nothing
    /// is claimed here. With the HUD light (and <see cref="VisorScanTable.LightOverScan"/>) the inks, marker lights and labels
    /// take its stencil-writing materials and each drawn node has its own region (<see cref="VisorScanLights"/>), owned by its
    /// holder; the ring has none.
    /// </summary>
    internal sealed class VisorFrameScanAttachment : VisorFrameAttachment, IScanModelView, IVisorInkUser
    {
        private const int Kinds = 3; // ScanLabelClass values
        private const int RingPoints = 96;
        private const int RimPoints = VisorFrameRim.Samples + 2; // the frame's two edges and the rim's samples between

        private static readonly float[] RingCos = new float[RingPoints];
        private static readonly float[] RingSin = new float[RingPoints];
        private static readonly float[] RimX = new float[RimPoints];
        private static readonly float[] RimBrow = new float[RimPoints];
        private static readonly float[] RimChin = new float[RimPoints];

        private readonly VisorScanModel _model = new VisorScanModel(0);
        private readonly VisorScanLights _lights = new VisorScanLights(0);
        private readonly VisorFrameStrokes _ring = new VisorFrameStrokes();
        private readonly Vector3[] _world = new Vector3[4];
        private readonly Vector2[] _screen = new Vector2[4]; // the picture's corners, screen px
        private readonly Vector2[] _corners = new Vector2[4]; // the picture's corners, frame px
        private readonly Canvas.WillRenderCanvases _follow;
        private VisorScanCount _count;
        private VisorMeshGroup[] _markers; // one per kind, copied from the bundle on the first build that finds them
        private Holder[] _holders = Array.Empty<Holder>();
        private RectTransform _edges; // null while the objects do not exist
        private RectTransform _ink;
        private VisorFrameInk _ringGlow;
        private VisorFrameInk _ringInk;
        private bool _ringDrawn;
        private bool _following;
        private HUDManager _hud;
        private Camera _camera; // the gameplay camera, read once a Present
        private Camera _ui;
        private float _centreX, _centreY, _gainX = 1f, _gainY = 1f; // the picture's centre, frame px, and its gains
        private VisorPlaneMap _toUnder = VisorPlaneMap.Identity; // the glass plane's frame px onto Under's, at the final pose
        private VisorPlaneMap _toPlane = VisorPlaneMap.Identity;
        private VisorFrameScrapRenderer _pickup; // the pickup line holding the total; null while none is held
        private int _totalCount = -1;
        private string _totalWords;
        private VisorHudLight _light;
        private VisorInk _inks;
        private Census _census; // Pilot runs only

        static VisorFrameScanAttachment()
        {
            for (int p = 0; p < RingPoints; p++)
            {
                double angle = 2.0 * Math.PI * p / RingPoints;
                RingCos[p] = (float)Math.Cos(angle);
                RingSin[p] = (float)Math.Sin(angle);
            }

            for (int p = 0; p < RimPoints; p++)
            {
                float x = p == 0 ? 0f : p == RimPoints - 1 ? VisorFrameRim.FrameWidth : VisorFrameRim.SampleX(p - 1);
                RimX[p] = x;
                RimBrow[p] = VisorFrameRim.BrowY(x);
                RimChin[p] = VisorFrameRim.ChinY(x);
            }
        }

        internal VisorFrameScanAttachment()
            : base("VisorFrameScan")
        {
            _follow = FollowNodes;
        }

        /// <summary>The ping starts the ring.</summary>
        public override float Play(HudMotionCue cue)
        {
            if (cue == HudMotionCue.ScanWave)
                _model.Ping(Time.time);
            return 0f;
        }

        /// <summary>
        /// The light's materials on every ink, marker light and label, and its regions over the drawn nodes; a light that
        /// goes takes its regions with it. Without its root or its objects (destroyed by Unity with
        /// <see cref="ImmersiveFrame.Under"/>) what is left goes.
        /// </summary>
        public override void UseLight(VisorHudLight light)
        {
            light = VisorScanTable.LightOverScan ? light : null;
            if (!ReferenceEquals(light, _light))
                UncoverAll();
            _light = light;
            if (!Built || _edges == null || _ink == null || _ringInk == null)
            {
                Drop();
                return;
            }

            _ringInk.material = light != null ? light.GraphicMaterial : null;
            for (int i = 0; i < _holders.Length; i++)
                _holders[i].UseLight(light);
        }

        void IVisorInkUser.UseInk(VisorInk ink) => _inks = ink;

        public void Present(ScanViewModel model)
        {
            long start = VisorFrameCost.Begin();
            VisorHudLight.Follow();
            Draw(model, Time.time);
            VisorFrameCost.End(VisorFrameCost.Scan, start);
            if (VisorPostFxHost.PilotLines)
                (_census ??= new Census()).Take(model, this);
        }

        protected override HudSurfaceAttachment ClaimStock(Transform stockRoot) => null;

        protected override void Build(RectTransform root)
        {
            RectTransform under = ImmersiveFrame.Under;
            if (under == null || !CopyMarkers())
                return;

            _ringGlow = VisorFrameInk.Create(under, "ScanRingGlow", _ring, true);
            _ringInk = VisorFrameInk.Create(under, "ScanRingInk", _ring, false);
            _ringGlow.CostPart = _ringInk.CostPart = VisorFrameCost.Scan;
            _edges = HairlineChrome.CreateRect(under, "ScanEdges");
            _ink = HairlineChrome.CreateRect(under, "ScanInk");
            BuildHolders(_model.Count);
        }

        protected override void ReleaseOtherStock() => Drop();

        private void Draw(ScanViewModel model, float now)
        {
            if (_edges == null)
                return;

            int count = model.SlotCount;
            if (count != _model.Count)
            {
                UncoverAll();
                _model.Resize(count);
                _lights.Resize(count);
                BuildHolders(count);
            }

            int fed = VisorScanFeed.Feed(model, _model, ref _count, out int scrap);
            HoldTotal(model.Total, scrap);
            if (fed == 0 && !_model.Active && !_model.RingShown(now))
                return;

            _hud = model.Hud;
            _camera = ScanOverlay.GameplayCamera();
            _ui = VisorUnderProjection.UiCamera();
            if (!ReadPicture() || !VisorScanFeed.View(_model, _corners, _screen, out _centreX, out _centreY, out _gainX, out _gainY))
            {
                Hide();
                return;
            }

            for (int i = 0; i < count; i++)
                Take(model.Slot(i), i);
            _model.Advance(now);
            for (int i = 0; i < count; i++)
                Prepare(i);
            DrawRing(now);
            if (_model.Active)
                Following(true);
            else
                Hide();
        }

        // The slot's node, its texts (written and measured only when they changed) and its point.
        private void Take(ScanSlot slot, int i)
        {
            Holder h = _holders[i];
            ScanNodeProperties node = slot.Node;
            h.Fed = slot.Visible && node != null;
            if (h.Fed)
            {
                if (!ReferenceEquals(node, h.Node))
                {
                    h.Node = node;
                    h.Target = node.transform;
                }

                if (ScanSlot.TextChanged(h.Header, slot.Header))
                    h.NameWidth = Write(h.Name, VisorScanTable.NameText(slot.Header), h.NameWidth);
                h.Header = slot.Header;
                bool scrap = slot.Class == ScanLabelClass.Scrap;
                if (scrap && slot.Value != h.ScrapValue)
                {
                    h.ScrapValue = slot.Value;
                    h.ValueWidth = Write(h.Value, VisorScanTable.ValueText(slot.Value), h.ValueWidth);
                }
                else if (!scrap && ScanSlot.TextChanged(h.Subtext, slot.Subtext))
                {
                    h.Subtext = slot.Subtext;
                    h.SubWidth = Write(h.Sub, VisorScanTable.SubText(slot.Subtext), h.SubWidth);
                }

                _model.Widths(i, h.NameWidth, scrap ? h.ValueWidth : h.SubWidth);
            }

            Locate(i);
        }

        // The node's point under the camera's pose now, while it is fed or still drawn.
        private void Locate(int i)
        {
            Holder h = _holders[i];
            Transform target = h.Target;
            if ((!h.Fed && !(_model.Alpha(i) > 0f)) || target == null)
                return;

            Vector3 viewport = _camera.WorldToViewportPoint(target.position);
            Project(viewport.x, viewport.y, out float x, out float y);
            _model.Point(i, viewport.x, viewport.y, viewport.z, x, y);
        }

        // The viewport point's frame px over the picture's corners, not held to the picture.
        private void Project(float u, float v, out float x, out float y)
        {
            Vector2 bottom = Vector2.LerpUnclamped(_corners[0], _corners[3], u);
            Vector2 top = Vector2.LerpUnclamped(_corners[1], _corners[2], u);
            Vector2 point = Vector2.LerpUnclamped(bottom, top, v);
            x = point.x;
            y = point.y;
        }

        // While the slot shows: its marker on a class change and its lines on a layout change, before the canvases update.
        private void Prepare(int i)
        {
            Holder h = _holders[i];
            if (h.Node == null || !(_model.Alpha(i) > 0f))
                return;

            int kind = (int)_model.Kind(i);
            if (kind != h.Kind)
                h.ShowKind(kind);
            int layout = _model.Layout(i);
            if (layout != h.Layout)
            {
                h.Layout = layout;
                h.Lay(_model.TwoLines(i), _model.DrawnSide(i));
            }
        }

        // While the ring shows, a closed ellipse about the picture's centre, round on the screen; cleared once it ends.
        private void DrawRing(float now)
        {
            if (!_model.RingShown(now))
            {
                if (!_ringDrawn)
                    return;
                _ringDrawn = false;
                _ring.Clear();
            }
            else
            {
                float radius = _model.RingRadius(now);
                float radiusX = radius / _gainX;
                float radiusY = radius / _gainY;
                float level = _model.RingLevel(now);
                _ring.Clear();
                _ring.Begin();
                for (int p = 0; p < RingPoints; p++)
                    _ring.Point(_centreX + radiusX * RingCos[p], _centreY + radiusY * RingSin[p], level);
                _ring.End(VisorScanTable.SweepWidth, true, ImmersiveStyle.Frame);
                _ringDrawn = true;
            }

            _ringGlow.SetVerticesDirty();
            _ringInk.SetVerticesDirty();
        }

        // After the camera's and the glass's last move: the nodes' points, the ink and the edge at that pose, the labels
        // placed there, the holders moved and the lights laid.
        private void FollowNodes()
        {
            if (_edges == null)
                return;

            long start = VisorFrameCost.Begin();
            if (ReadPicture() && ReadGlass())
            {
                for (int i = 0; i < _holders.Length; i++)
                    Locate(i);
                GiveEdges();
                _model.Place(Time.time);
                for (int i = 0; i < _holders.Length; i++)
                    Apply(i);
                Light();
            }

            VisorFrameCost.End(VisorFrameCost.Scan, start);
        }

        // The frame's ink boxes and the rim's lines carried from the glass plane onto Under, and the picture's box. The rim is
        // the helmet's and keeps its size while the fit draws the frame smaller, so it is carried at the fit's factor.
        private void GiveEdges()
        {
            _model.ClearInk();
            VisorInk inks = _inks;
            int boxes = inks != null ? inks.Count : 0;
            for (int b = 0; b < boxes; b++)
            {
                inks.Get(b, out float left, out float top, out float right, out float bottom);
                if (!(right > left) || !(bottom > top))
                    continue;
                _toUnder.MapBox(left, top, right, bottom, out left, out top, out right, out bottom);
                if (float.IsFinite(left) && float.IsFinite(top) && float.IsFinite(right) && float.IsFinite(bottom))
                    _model.AddInk(left, top, right, bottom);
            }

            _model.Edge(Math.Max(_corners[0].x, _corners[1].x), Math.Max(_corners[1].y, _corners[2].y),
                Math.Min(_corners[2].x, _corners[3].x), Math.Min(_corners[0].y, _corners[3].y));
            float factor = ImmersiveFrame.Fit.Factor;
            for (int p = 0; p < RimPoints; p++)
            {
                float x = VisorFrameFit.Unfit(RimX[p], VisorGlassPoseModel.OriginX, factor);
                _toUnder.Map(x, VisorFrameFit.Unfit(RimBrow[p], VisorGlassPoseModel.OriginY, factor), out float browX, out float browY);
                _toUnder.Map(x, VisorFrameFit.Unfit(RimChin[p], VisorGlassPoseModel.OriginY, factor), out float chinX, out float chinY);
                if (float.IsFinite(browX) && float.IsFinite(browY) && float.IsFinite(chinX) && float.IsFinite(chinY))
                    _model.AddRim(browX, browY, chinX, chinY);
            }
        }

        // The slot's holders at the final pose: the alpha (0 at once for a destroyed node), the marker's point, and the
        // label's side, lift and alpha.
        private void Apply(int i)
        {
            Holder h = _holders[i];
            float alpha = h.Node != null ? _model.Alpha(i) : 0f;
            h.SetAlpha(alpha);
            if (!(alpha > 0f))
                return;

            h.Move(_model.X(i), _model.Y(i));
            h.Side(_model.DrawnSide(i));
            h.Raise(_model.Lift(i));
            h.SetLabelAlpha(_model.LabelAlpha(i));
        }

        // Each drawn node's light over its ink carried onto the glass plane, owned by its holder; at most a few laid a
        // frame, and taken away once the node is not drawn, leaves the view or its box is one no light should cover.
        private void Light()
        {
            if (_light == null)
                return;

            for (int i = 0; i < _holders.Length; i++)
            {
                Holder h = _holders[i];
                if (h.Alpha > 0f && _model.InkBox(i, out float left, out float top, out float right, out float bottom))
                {
                    _toPlane.MapBox(left, top, right, bottom, out left, out top, out right, out bottom);
                    if (_lights.Want(i, left, top, right, bottom))
                        continue;
                }

                if (_lights.Drop(i))
                    _light.Uncover(h);
            }

            int laid = _lights.Decide();
            for (int k = 0; k < laid; k++)
            {
                int slot = _lights.Laid(k);
                _lights.Box(slot, out float left, out float top, out float right, out float bottom);
                _light.Cover(_holders[slot], left, top, right, bottom, true);
            }
        }

        // Every node's light taken away; the light itself may be gone already.
        private void UncoverAll()
        {
            int count = Math.Min(_holders.Length, _lights.Count);
            for (int i = 0; i < count; i++)
            {
                if (_lights.Drop(i) && _light != null)
                    _light.Uncover(_holders[i]);
            }

            _lights.Forget();
        }

        // The picture's corners on Under in frame px and in screen px (VisorUnderProjection.Picture); false without the
        // picture, a camera or Under.
        private bool ReadPicture() =>
            _camera != null && VisorUnderProjection.Picture(_hud != null ? _hud.playerScreenRectTransform : null, _ui, _world, _screen, _corners);

        // The glass plane's frame px onto Under's through the UI camera, and back; false without the plane.
        private bool ReadGlass()
        {
            if (!VisorUnderProjection.Glass(_ui, out VisorPlaneMap toUnder))
                return false;

            _toUnder = toUnder;
            _toPlane = toUnder.Inverse();
            return true;
        }

        // While the game shows the total, holds it and its words on the scrap pickup line; lets it fade once it hides.
        private void HoldTotal(ScanTotal total, int scrap)
        {
            if (total == null || !total.Visible)
            {
                ReleaseTotal(true);
                return;
            }

            if (scrap != _totalCount)
            {
                _totalCount = scrap;
                _totalWords = VisorScanTable.TotalWords(scrap);
            }

            if (_pickup == null)
                _pickup = ImmersiveSurfaces.Live.For(HudSurface.ScrapCollected) as VisorFrameScrapRenderer;
            _pickup?.HoldTotal(total.Text, _totalWords);
        }

        private void ReleaseTotal(bool fade)
        {
            VisorFrameScrapRenderer pickup = _pickup;
            _pickup = null;
            pickup?.ReleaseTotal(fade);
        }

        // Nothing shows: every holder at alpha 0, the ring cleared, the handler off, the lights gone.
        private void Hide()
        {
            for (int i = 0; i < _holders.Length; i++)
                _holders[i].SetAlpha(0f);
            if (_ringDrawn)
            {
                _ringDrawn = false;
                _ring.Clear();
                _ringGlow.SetVerticesDirty();
                _ringInk.SetVerticesDirty();
            }

            Following(false);
            UncoverAll();
        }

        // At a dispose, a hand-back or a layer's loss: the handler off, the lights gone, the total gone at once (the stock
        // total may show in the same call), and the holders and the ring destroyed now, each only while Unity has not
        // destroyed it already.
        private void Drop()
        {
            Following(false);
            UncoverAll();
            ReleaseTotal(false);
            DestroyNow(_ringGlow);
            DestroyNow(_ringInk);
            DestroyNow(_edges);
            DestroyNow(_ink);
            _edges = _ink = null;
            _ringGlow = _ringInk = null;
            _holders = Array.Empty<Holder>();
            _ringDrawn = false;
            _ring.Clear();
        }

        private static void DestroyNow(Component part)
        {
            if (part != null)
                UnityEngine.Object.DestroyImmediate(part.gameObject);
        }

        private void Following(bool on)
        {
            if (on == _following)
                return;
            _following = on;
            if (on)
                Canvas.willRenderCanvases += _follow;
            else
                Canvas.willRenderCanvases -= _follow;
        }

        // A holder pair for each slot, the old ones destroyed.
        private void BuildHolders(int count)
        {
            if (_edges == null || _ink == null)
                return;

            for (int i = 0; i < _holders.Length; i++)
            {
                DestroyNow(_holders[i].Edge);
                DestroyNow(_holders[i].Ink);
            }

            _holders = new Holder[count];
            TMP_FontAsset font = Font();
            for (int i = 0; i < count; i++)
            {
                _holders[i] = new Holder(_edges, _ink, _markers, font);
                _holders[i].UseLight(_light);
            }
        }

        // Each kind's marker group at its level, the enemy's dropped onto the node point; false while the bundle lacks one.
        private bool CopyMarkers()
        {
            if (_markers != null)
                return true;

            var markers = new VisorMeshGroup[Kinds];
            for (int k = 0; k < Kinds; k++)
            {
                var kind = (ScanLabelClass)k;
                VisorMeshPart part = ImmersiveThemePackage.Part(VisorScanTable.PartName(kind));
                if (part == null)
                    return false;
                markers[k] = new VisorMeshGroup(part);
                markers[k].SetLevel(0, VisorScanTable.PartLevel(kind));
                markers[k].Place(0f, VisorScanTable.PartDrop(kind), 0f);
            }

            _markers = markers;
            return true;
        }

        private static float Write(VisorFrameLabel label, string text, float width) => label.SetText(text) ? label.Measure() : width;

        /// <summary>One slot's two holders, in px about the marker, and what was last written to them.</summary>
        private sealed class Holder : IVisorHudLightOwner
        {
            internal readonly RectTransform Edge;
            internal readonly RectTransform Ink;
            internal readonly VisorFrameLabel Name;
            internal readonly VisorFrameLabel Value;
            internal readonly VisorFrameLabel Sub;
            internal ScanNodeProperties Node;
            internal Transform Target;
            internal bool Fed;
            internal string Header;
            internal string Subtext;
            internal int ScrapValue = int.MinValue;
            internal float NameWidth;
            internal float ValueWidth;
            internal float SubWidth;
            internal int Kind = -1;
            internal int Layout = -1;
            internal float Alpha;

            /// <summary>The alpha the node's ink shows at: the marker's group's.</summary>
            public float LightAlpha => Alpha;

            private readonly CanvasGroup _edgeGroup;
            private readonly CanvasGroup _inkGroup;
            private readonly CanvasGroup _labelEdge;
            private readonly CanvasGroup _labelInk;
            private readonly RectTransform _lines; // lifts the text lines
            private readonly VisorFrameMesh[] _unders = new VisorFrameMesh[Kinds];
            private readonly VisorFrameMesh[] _lights = new VisorFrameMesh[Kinds];
            private readonly VisorFrameStrokes _leader = new VisorFrameStrokes();
            private readonly VisorFrameInk _leaderGlow;
            private readonly VisorFrameInk _leaderInk;
            private Vector2 _position = new Vector2(float.NaN, float.NaN);
            private bool _twoLines;
            private int _side;
            private float _lift = float.NaN;
            private float _labelAlpha;

            internal Holder(RectTransform edges, RectTransform ink, VisorMeshGroup[] markers, TMP_FontAsset font)
            {
                Edge = HairlineChrome.CreateRect(edges, "Slot");
                Ink = HairlineChrome.CreateRect(ink, "Slot");
                _edgeGroup = HiddenGroup(Edge);
                _inkGroup = HiddenGroup(Ink);
                for (int k = 0; k < Kinds; k++)
                {
                    _unders[k] = VisorFrameMesh.Create(Edge, "MarkerUnder", markers[k].Under);
                    _lights[k] = VisorFrameMesh.Create(Ink, "MarkerLight", markers[k].Light);
                    _unders[k].enabled = _lights[k].enabled = false;
                }

                RectTransform labelEdge = HairlineChrome.CreateRect(Edge, "LabelEdge");
                RectTransform labelInk = HairlineChrome.CreateRect(Ink, "LabelInk");
                _labelEdge = HiddenGroup(labelEdge);
                _labelInk = HiddenGroup(labelInk);
                _leaderGlow = VisorFrameInk.Create(labelEdge, "LeaderGlow", _leader, true);
                _leaderInk = VisorFrameInk.Create(labelInk, "LeaderInk", _leader, false);
                _leaderGlow.CostPart = _leaderInk.CostPart = VisorFrameCost.Scan;
                _lines = HairlineChrome.CreateRect(labelInk, "Lines");
                Name = new VisorFrameLabel(_lines, "Name", font, VisorScanTable.NameCap, VisorScanTable.NameLevelAlone,
                    TextAlignmentOptions.BaselineLeft, ImmersiveStyle.Frame);
                Name.SetSpacing(VisorScanTable.NameSpacing);
                Value = new VisorFrameLabel(_lines, "Value", font, VisorScanTable.ValueCap, VisorScanTable.ValueLevel,
                    TextAlignmentOptions.BaselineLeft, ImmersiveStyle.Frame);
                Sub = new VisorFrameLabel(_lines, "Sub", font, VisorScanTable.NameCap, VisorScanTable.SubLevel,
                    TextAlignmentOptions.BaselineLeft, ImmersiveStyle.Frame);
                Sub.SetSpacing(VisorScanTable.NameSpacing);
            }

            internal void SetAlpha(float alpha)
            {
                if (alpha == Alpha)
                    return;
                Alpha = alpha;
                _edgeGroup.alpha = _inkGroup.alpha = alpha;
            }

            internal void SetLabelAlpha(float alpha)
            {
                if (alpha == _labelAlpha)
                    return;
                _labelAlpha = alpha;
                _labelEdge.alpha = _labelInk.alpha = alpha;
            }

            internal void ShowKind(int kind)
            {
                Kind = kind;
                for (int k = 0; k < Kinds; k++)
                    _unders[k].enabled = _lights[k].enabled = k == kind;
                Name.SetColour(VisorScanTable.NameColour((ScanLabelClass)kind));
            }

            // The light's materials on the marker lights, the leader ink and the labels; nothing once Unity destroyed the holder.
            internal void UseLight(VisorHudLight light)
            {
                if (Ink == null || Edge == null)
                    return;

                Material graphic = light != null ? light.GraphicMaterial : null;
                for (int k = 0; k < Kinds; k++)
                    _lights[k].material = graphic;
                _leaderInk.material = graphic;
                Name.UseLight(light);
                Value.UseLight(light);
                Sub.UseLight(light);
            }

            // The name's level and which second line shows (a scrap's value, any other node's sub text), then the lines on side.
            internal void Lay(bool twoLines, int side)
            {
                bool scrap = Kind == (int)ScanLabelClass.Scrap;
                _twoLines = twoLines;
                Name.SetLevel(VisorScanTable.NameLevel(scrap));
                Value.Show(twoLines && scrap);
                Sub.Show(twoLines && !scrap);
                PlaceLines(side);
            }

            internal void Side(int side)
            {
                if (side != _side)
                    PlaceLines(side);
            }

            // The lift: the lines' rect up by the steps, and a stepped label's leader rebuilt now, as the canvases have
            // updated already this frame.
            internal void Raise(float lift)
            {
                if (lift == _lift)
                    return;
                _lift = lift;
                _lines.anchoredPosition = new Vector2(0f, VisorScanTable.StepPx * lift);
                _leader.Clear();
                if (VisorScanTable.HasLeader(lift))
                {
                    VisorScanTable.Leader(_side, _twoLines, lift, out float fromX, out float fromY, out float toX, out float toY);
                    _leader.Line(fromX, fromY, toX, toY, VisorScanTable.LeaderLevel, VisorScanTable.LeaderWidth, ImmersiveStyle.Frame);
                }

                _leaderGlow.SetVerticesDirty();
                _leaderInk.SetVerticesDirty();
                _leaderGlow.Rebuild(CanvasUpdate.PreRender);
                _leaderInk.Rebuild(CanvasUpdate.PreRender);
            }

            // The marker's frame px point: the holder moves everything in it by the same translation.
            internal void Move(float x, float y)
            {
                var position = new Vector2(x, -y);
                if (position == _position)
                    return;
                _position = position;
                Edge.anchoredPosition = Ink.anchoredPosition = position;
            }

            // Each text line starts on its side at step 0 (a left one ends at the offset); the leader follows at the next lift.
            private void PlaceLines(int side)
            {
                _side = side;
                bool scrap = Kind == (int)ScanLabelClass.Scrap;
                Name.Place(VisorScanTable.TextStart(side, NameWidth), VisorScanTable.NameBaseline(_twoLines, 0f), 0f, 0f);
                if (_twoLines)
                {
                    VisorFrameLabel second = scrap ? Value : Sub;
                    second.Place(VisorScanTable.TextStart(side, scrap ? ValueWidth : SubWidth), VisorScanTable.ValueBaselineAt(0f), 0f, 0f);
                }

                _lift = float.NaN;
            }

            private static CanvasGroup HiddenGroup(RectTransform rect)
            {
                CanvasGroup group = rect.gameObject.AddComponent<CanvasGroup>();
                group.interactable = false;
                group.blocksRaycasts = false;
                group.alpha = 0f;
                return group;
            }
        }

        /// <summary>
        /// The scan's Pilot lines (<see cref="VisorPostFxHost.PilotLines"/>): one when the scan starts to show, one when its
        /// nodes or their states change (at most every <see cref="ChangeGap"/> seconds), one every <see cref="Beat"/> seconds
        /// while it shows, and one when it ends. Each gives the nodes fed, the markers drawn, the labels drawn, the labels not
        /// drawn for want of a clear place, the fed nodes out of view, and each fed node's header, class and state. It also
        /// tells <see cref="VisorFrameCost"/> each frame the scan shows. Made on the first Pilot frame only.
        /// </summary>
        private sealed class Census
        {
            private const float ChangeGap = 0.5f;
            private const float Beat = 1f;

            private const int NotFed = 0;
            private const int Drawn = 1;
            private const int NoPlace = 2;
            private const int ChangingSide = 3;
            private const int Behind = 4;
            private const int Outside = 5;
            private const int Waiting = 6;
            private const int FadingIn = 7;
            private const int NodeGone = 8;
            private const int NoHolder = 9;
            private const int NotBuilt = 10;

            private static readonly string[] States =
            {
                "not fed", "drawn", "label hidden: no clear place", "label changing side", "behind the camera", "out of view",
                "waiting for the ring", "fading in", "node gone", "no holder", "not built: no marker part or no glass",
            };

            private readonly StringBuilder _line = new StringBuilder(512);
            private int[] _states = Array.Empty<int>();
            private int[] _logged = Array.Empty<int>();
            private bool _shown;
            private float _loggedAt;

            internal void Take(ScanViewModel model, VisorFrameScanAttachment scan)
            {
                int count = model.SlotCount;
                if (_states.Length != count)
                {
                    _states = new int[count];
                    _logged = new int[count];
                }

                int fed = 0, markers = 0, labels = 0, crowded = 0, outside = 0;
                bool changed = false;
                for (int i = 0; i < count; i++)
                {
                    ScanSlot slot = model.Slot(i);
                    int state = slot.Visible && slot.Node != null ? State(scan, i) : NotFed;
                    if (state != NotFed)
                        fed++;
                    if (state == Behind || state == Outside)
                        outside++;
                    if (Marker(scan, i))
                    {
                        markers++;
                        if (scan._model.Placed(i))
                            labels++;
                        else
                            crowded++;
                    }

                    changed |= state != _logged[i];
                    _states[i] = state;
                }

                bool shown = fed > 0 || markers > 0;
                if (shown)
                    VisorFrameCost.ScanShown(markers);

                float now = Time.unscaledTime;
                string what = shown && !_shown ? "start"
                    : !shown && _shown ? "end"
                    : shown && changed && now - _loggedAt >= ChangeGap ? "change"
                    : shown && now - _loggedAt >= Beat ? "showing"
                    : null;
                _shown = shown;
                if (what == null)
                    return;

                _loggedAt = now;
                Array.Copy(_states, _logged, count);
                _line.Clear();
                _line.Append("scan ").Append(what).Append(": fed ").Append(fed).Append(", markers drawn ").Append(markers)
                    .Append(", labels drawn ").Append(labels).Append(", labels without a clear place ").Append(crowded)
                    .Append(", fed out of view ").Append(outside);
                for (int i = 0; i < count; i++)
                {
                    if (_states[i] == NotFed)
                        continue;
                    ScanSlot slot = model.Slot(i);
                    _line.Append(" | ").Append(i).Append(" \"").Append(slot.Header).Append("\" type ")
                        .Append(slot.Node != null ? slot.Node.nodeType.ToString(CultureInfo.InvariantCulture) : "-")
                        .Append(": ").Append(States[_states[i]]);
                }

                VisorPostFxHost.Info(_line.ToString());
            }

            private static bool Marker(VisorFrameScanAttachment scan, int i) =>
                scan._edges != null && i < scan._holders.Length && scan._holders[i].Alpha > 0f;

            private static int State(VisorFrameScanAttachment scan, int i)
            {
                if (scan._edges == null)
                    return NotBuilt;
                if (i >= scan._holders.Length)
                    return NoHolder;
                VisorScanModel model = scan._model;
                if (scan._holders[i].Node == null)
                    return NodeGone;
                if (!model.Front(i))
                    return Behind;
                if (!model.Seen(i))
                    return Outside;
                if (model.Waits(i))
                    return Waiting;
                if (!(model.Alpha(i) > 0f))
                    return FadingIn;
                if (!model.Placed(i))
                    return NoPlace;
                return model.LabelAlpha(i) > 0f ? Drawn : ChangingSide;
            }
        }
    }
}
