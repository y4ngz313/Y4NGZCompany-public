using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Y4NGZUI.Themes.Hairline;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The visor radar (picture U1): Upgrades' Command Net radar as ink in a ring at the glass's lower left, the stock
    /// picture inside it (<see cref="VisorRadarPicture"/>) and a mark for each of Upgrades' markers, appearing and
    /// disappearing on <see cref="VisorRadarTimeline"/>. One scope for the one radar, apart from the attachment that binds
    /// it, so the disappear plays from the marks last read after Upgrades hid, let go or destroyed its root. It runs once a
    /// frame on <see cref="Canvas.willRenderCanvases"/> while bound or animating: it holds the stock root hidden, steps the
    /// timeline on whether the root shows (<see cref="VisorRadarModel.Wanted"/>), holds the chat's corner
    /// (<see cref="VisorChatCorner"/>) from the moment the radar is wanted until it is hidden (<see cref="VisorRadarTimeline.Done"/>), builds its
    /// objects on <see cref="ImmersiveFrame.Plane"/> once it draws and destroys them when it is done. The strokes rebuild
    /// only when the progress or a mark changed; reading the markers allocates nothing once their pools were seen.
    /// </summary>
    internal sealed class VisorRadarScope : IVisorHudLightMember, IHudFlickerMember
    {
        internal static readonly VisorRadarScope Live = new VisorRadarScope();

        // The ring's and the circles' points: from 12 o'clock clockwise, frame px (y down).
        private const int RingPoints = 96;
        private static readonly float[] Cos = new float[RingPoints];
        private static readonly float[] Sin = new float[RingPoints];

        private readonly VisorRadarTimeline _timeline = new VisorRadarTimeline();
        private readonly VisorRadarPicture _picture = new VisorRadarPicture();
        private readonly VisorFrameStrokes _strokes = new VisorFrameStrokes();
        private readonly List<Seen> _tactical = new List<Seen>(16); // by child index
        private readonly List<Seen> _navigation = new List<Seen>(16);
        private readonly float[] _chevron = new float[8];
        private readonly Canvas.WillRenderCanvases _tick;
        private readonly Action _onLayerDestroying;
        private Mark[] _marks = new Mark[16];
        private int _markCount;
        private bool _marksChanged;

        private VisorFrameRadarRenderer.Attachment _claim;
        private Transform _root;
        private RawImage _radar;
        private RectTransform _tacticalLayer;
        private RectTransform _navigationLayer;

        private RectTransform _glass;
        private CanvasGroup _flicker;
        private VisorFrameInk _glow;
        private VisorFrameInk _ink;
        private VisorInk _inkBoxes;
        private float _drawn = -1f; // the progress the strokes were built at
        private bool _subscribed;
        private bool _cornerHeld;
        private int _frame = -1;

        static VisorRadarScope()
        {
            for (int k = 0; k < RingPoints; k++)
            {
                double angle = 2.0 * Math.PI * k / RingPoints - Math.PI / 2.0;
                Cos[k] = (float)Math.Cos(angle);
                Sin[k] = (float)Math.Sin(angle);
            }
        }

        private VisorRadarScope()
        {
            _tick = Tick;
            _onLayerDestroying = OnLayerDestroying;
        }

        /// <summary>A mark as last read, frame px.</summary>
        private struct Mark
        {
            internal VisorRadarMark Kind;
            internal float X;
            internal float Y;
            internal float Degrees; // the self chevron's turn
        }

        /// <summary>
        /// <paramref name="claim"/> now holds Upgrades' <paramref name="root"/>: the radar follows it from the next frame
        /// on. Finds the root's picture and marker layers.
        /// </summary>
        internal void Bind(VisorFrameRadarRenderer.Attachment claim, Transform root)
        {
            _claim = claim;
            _root = root;
            Transform radar = root.Find(HairlineUpgradesHudLook.MinimapRadar);
            _radar = radar != null ? radar.GetComponent<RawImage>() : null;
            _tacticalLayer = root.Find(HairlineUpgradesHudLook.MinimapTacticalMarkers) as RectTransform;
            _navigationLayer = root.Find(HairlineUpgradesHudLook.MinimapNavigationMarkers) as RectTransform;
            _picture.Forget();
            Subscribe();
        }

        /// <summary><paramref name="claim"/> let its root go: the radar disappears from the marks it last read.</summary>
        internal void Unbind(VisorFrameRadarRenderer.Attachment claim)
        {
            if (!ReferenceEquals(_claim, claim))
                return;
            _claim = null;
            _root = null;
            _radar = null;
            _tacticalLayer = null;
            _navigationLayer = null;
            _picture.Forget();
        }

        /// <summary>The alpha the radar's ink shows at: its glass group's (the flicker's); 0 without objects.</summary>
        public float LightAlpha => _flicker != null ? _flicker.alpha : 0f;

        public void UseLight(VisorHudLight light)
        {
            if (_glass == null)
                return;
            Material material = light != null ? light.GraphicMaterial : null;
            _ink.material = material;
            _picture.UseLight(material);
            if (light != null)
            {
                light.Cover(this, VisorRadarTable.Left - VisorRadarTable.CoverMargin, VisorRadarTable.Top - VisorRadarTable.CoverMargin,
                    VisorRadarTable.Right + VisorRadarTable.CoverMargin, VisorRadarTable.Bottom + VisorRadarTable.CoverMargin);
            }
        }

        HudFlickerSurface IHudFlickerMember.FlickerSurface => HudFlickerSurface.Radar;

        /// <summary>The radar joins with its objects and leaves when they go, so it shows whenever it is a member.</summary>
        bool IHudFlickerMember.FlickerShows => true;

        /// <summary>The radar's whole alpha takes the flicker multiplier through a group on its root, written only when it changes.</summary>
        void IHudFlickerMember.ReapplyFlicker()
        {
            if (_flicker == null)
                return;
            float alpha = HudFlicker.Multiplier(HudFlickerSurface.Radar);
            if (_flicker.alpha != alpha)
                _flicker.alpha = alpha;
        }

        private void Tick()
        {
            try
            {
                // Every call: a forced canvas update may tick before Upgrades raises its root later in the frame.
                _claim?.HoldStock();
                int frame = Time.frameCount;
                if (frame == _frame)
                    return;
                _frame = frame;
                Step(Time.unscaledDeltaTime);
            }
            catch (Exception e)
            {
                // Stands down for good: Upgrades' own radar shows again until a new claim binds.
                UiPlugin.Log?.LogError("Visor radar: stood down after a fault, so Upgrades' own radar shows: " + e);
                try
                {
                    VisorFrameRadarRenderer.Attachment claim = _claim;
                    Unbind(claim);
                    claim?.HandBack();
                    _timeline.Reset();
                    Drop();
                }
                finally
                {
                    Unsubscribe();
                }
            }
        }

        private void Step(float seconds)
        {
            if ((object)_glass != null && _glass == null)
                Drop(); // destroyed with a layer that went unannounced

            RectTransform plane = ImmersiveFrame.Plane;
            if (!ImmersiveFrame.Draws || plane == null)
            {
                _timeline.Reset();
                Settle();
                return;
            }

            bool alive = _root != null;
            bool wanted = VisorRadarModel.Wanted(_claim != null, alive, alive && _root.gameObject.activeInHierarchy);
            _timeline.Step(seconds, wanted);
            Corner(_timeline.HoldsCorner);
            if (_timeline.Done)
            {
                Settle();
                return;
            }

            if (_timeline.Draws && _glass == null)
                Build(plane);
            if (wanted)
                ReadMarks();
            if (_glass != null)
            {
                float progress = _timeline.Progress;
                if (progress != _drawn || _marksChanged)
                {
                    _drawn = progress;
                    Draw();
                }

                _picture.Show(VisorRadarModel.PictureLevel(_timeline.Content, _claim != null, _radar != null && _radar.enabled));
                if (_timeline.Draws)
                    _inkBoxes?.Report(this, VisorRadarTable.Left, VisorRadarTable.Top, VisorRadarTable.Right, VisorRadarTable.Bottom);
                else
                    _inkBoxes?.Clear(this);
                VisorHudLight.Follow();
            }

            _marksChanged = false;
            if (wanted)
                _picture.Request(_radar, Time.unscaledTime);
        }

        // Nothing to show: the objects go, and the tick with them once nothing is bound.
        private void Settle()
        {
            Drop();
            if (_claim == null)
                Unsubscribe();
        }

        private void OnLayerDestroying()
        {
            _timeline.Reset();
            Drop();
        }

        private void Build(RectTransform plane)
        {
            _glass = HairlineChrome.CreateRect(plane, "VisorRadar");
            ImmersiveFrame.Pin(this, _glass, VisorFrameGroup.Radar);
            _glass.gameObject.AddComponent<Canvas>();
            _flicker = _glass.gameObject.AddComponent<CanvasGroup>();
            _flicker.interactable = false;
            _flicker.blocksRaycasts = false;
            _flicker.alpha = HudFlicker.Multiplier(HudFlickerSurface.Radar);
            _picture.Build(_glass);
            _glow = VisorFrameInk.Create(_glass, "RadarGlow", _strokes, glow: true);
            _ink = VisorFrameInk.Create(_glass, "RadarInk", _strokes, glow: false);
            _inkBoxes = ImmersiveFrame.Ink;
            _drawn = -1f;
            VisorHudLight.Join(this);
            HudFlicker.Join(this);
        }

        private void Drop()
        {
            Corner(false);
            _picture.Drop();
            if ((object)_glass == null)
                return;

            VisorHudLight.Leave(this);
            HudFlicker.Leave(this);
            ImmersiveFrame.Unpin(this);
            _inkBoxes?.Clear(this);
            if (_glass != null)
                UnityEngine.Object.DestroyImmediate(_glass.gameObject);
            _glass = null;
            _flicker = null;
            _glow = null;
            _ink = null;
            _inkBoxes = null;
            _strokes.Clear();
        }

        private void Corner(bool hold)
        {
            if (hold == _cornerHeld)
                return;
            _cornerHeld = hold;
            if (hold)
                VisorChatCorner.Hold(VisorRadarTable.ChatLimit);
            else
                VisorChatCorner.Release();
        }

        private void Subscribe()
        {
            if (_subscribed)
                return;
            _subscribed = true;
            Canvas.willRenderCanvases += _tick;
            ImmersiveFrame.LayerDestroying += _onLayerDestroying;
        }

        private void Unsubscribe()
        {
            if (!_subscribed)
                return;
            _subscribed = false;
            Canvas.willRenderCanvases -= _tick;
            ImmersiveFrame.LayerDestroying -= _onLayerDestroying;
        }

        // ----------------------------------------------------------------------------------------------- the marks

        private void ReadMarks()
        {
            int count = Read(_tacticalLayer, _tactical, 0);
            count = Read(_navigationLayer, _navigation, count);
            if (count != _markCount)
            {
                _markCount = count;
                _marksChanged = true;
            }
        }

        // Puts a mark for each active marker under layer from marks[count] on; the new count.
        private int Read(RectTransform layer, List<Seen> seen, int count)
        {
            if (layer == null)
                return count;

            Rect area = layer.rect;
            int children = layer.childCount;
            for (int i = 0; i < children; i++)
            {
                Transform child = layer.GetChild(i);
                if (!child.gameObject.activeSelf)
                    continue;
                while (seen.Count <= i)
                    seen.Add(new Seen());
                Seen marker = seen[i];
                if (ReferenceEquals(marker.Transform, child))
                    marker.Follow();
                else
                    marker.Look(child);
                if (marker.Rect == null)
                    continue;

                Vector2 at = marker.Rect.anchoredPosition;
                if (!VisorRadarModel.Place(at.x, at.y, area.width, area.height, out float x, out float y))
                    continue;
                float degrees = marker.Kind == VisorRadarMark.Self ? marker.Rect.localEulerAngles.z : 0f;
                count = Put(count, marker.Kind, x, y, degrees);
            }

            return count;
        }

        private int Put(int index, VisorRadarMark kind, float x, float y, float degrees)
        {
            if (index == _marks.Length)
                Array.Resize(ref _marks, index * 2);
            ref Mark mark = ref _marks[index];
            if (index >= _markCount || mark.Kind != kind || mark.X != x || mark.Y != y || mark.Degrees != degrees)
            {
                mark.Kind = kind;
                mark.X = x;
                mark.Y = y;
                mark.Degrees = degrees;
                _marksChanged = true;
            }

            return index + 1;
        }

        /// <summary>
        /// One of Upgrades' pooled markers as last seen. Its name is read when it is first seen and again only when its
        /// colours or size changed: Upgrades renames a marker that takes another kind and sets that kind's colour and
        /// size with it, so reading names every frame (an allocation each) is never needed.
        /// </summary>
        private sealed class Seen
        {
            internal Transform Transform;
            internal RectTransform Rect;
            internal VisorRadarMark Kind;
            private Graphic _own;
            private Graphic _inner; // a tactical dot's fill carries its colour
            private Color _ownColour;
            private Color _innerColour;
            private Vector2 _size;

            internal void Look(Transform marker)
            {
                Transform = marker;
                Rect = marker as RectTransform;
                _own = marker.GetComponent<Graphic>();
                _inner = marker.childCount > 0 ? marker.GetChild(0).GetComponent<Graphic>() : null;
                Name();
            }

            internal void Follow()
            {
                if ((_own != null && _own.color != _ownColour) || (_inner != null && _inner.color != _innerColour)
                    || (Rect != null && Rect.sizeDelta != _size))
                    Name();
            }

            private void Name()
            {
                _ownColour = _own != null ? _own.color : default;
                _innerColour = _inner != null ? _inner.color : default;
                _size = Rect != null ? Rect.sizeDelta : default;
                Kind = VisorRadarModel.MarkOf(Transform.name);
            }
        }

        // ----------------------------------------------------------------------------------------------- the strokes

        private void Draw()
        {
            _strokes.Clear();
            Color32 frame = ImmersiveStyle.Frame;
            float arc = _timeline.RingArc;
            if (arc > 0f)
                Ring(arc, frame);
            float sweep = _timeline.SweepLevel;
            if (sweep > 0f)
                Circle(VisorRadarTable.CentreX, VisorRadarTable.CentreY, _timeline.SweepRadius, 1, VisorRadarTable.SweepWidth, sweep, frame);

            float content = _timeline.Content;
            if (content > 0f)
            {
                // The self chevron last, over the rest.
                for (int i = 0; i < _markCount; i++)
                {
                    if (_marks[i].Kind != VisorRadarMark.Self)
                        DrawMark(in _marks[i], content);
                }

                for (int i = 0; i < _markCount; i++)
                {
                    if (_marks[i].Kind == VisorRadarMark.Self)
                        DrawMark(in _marks[i], content);
                }
            }

            _glow.SetVerticesDirty();
            _ink.SetVerticesDirty();
        }

        // The ring from 12 o'clock clockwise over arc of its turn; closed once whole.
        private void Ring(float arc, Color32 colour)
        {
            float radius = VisorRadarTable.Radius;
            float level = VisorRadarTable.RingLevel;
            _strokes.Begin();
            if (arc >= 1f)
            {
                for (int k = 0; k < RingPoints; k++)
                    _strokes.Point(VisorRadarTable.CentreX + radius * Cos[k], VisorRadarTable.CentreY + radius * Sin[k], level);
                _strokes.End(VisorRadarTable.RingWidth, true, colour);
                return;
            }

            float reach = arc * RingPoints;
            int whole = (int)reach;
            for (int k = 0; k <= whole; k++)
                _strokes.Point(VisorRadarTable.CentreX + radius * Cos[k], VisorRadarTable.CentreY + radius * Sin[k], level);
            if (reach > whole)
            {
                double angle = 2.0 * Math.PI * arc - Math.PI / 2.0;
                _strokes.Point(VisorRadarTable.CentreX + radius * (float)Math.Cos(angle),
                    VisorRadarTable.CentreY + radius * (float)Math.Sin(angle), level);
            }

            _strokes.End(VisorRadarTable.RingWidth, false, colour);
        }

        // A closed circle through every stride-th ring point; a disc of radius r is the circle at r / 2, r wide.
        private void Circle(float x, float y, float radius, int stride, float width, float level, Color32 colour)
        {
            _strokes.Begin();
            for (int k = 0; k < RingPoints; k += stride)
                _strokes.Point(x + radius * Cos[k], y + radius * Sin[k], level);
            _strokes.End(width, true, colour);
        }

        private void DrawMark(in Mark mark, float content)
        {
            VisorRadarMarkStyle style = VisorRadarTable.Style(mark.Kind);
            float level = style.Level * content;
            Color32 colour = style.Warning ? ImmersiveStyle.Warning : ImmersiveStyle.Frame;
            float x = mark.X;
            float y = mark.Y;
            float size = style.Size;
            switch (mark.Kind)
            {
                case VisorRadarMark.Self:
                    Chevron(x, y, mark.Degrees, level, colour);
                    break;
                case VisorRadarMark.EntranceMain:
                case VisorRadarMark.EntranceFire:
                    Quad(x, y - size, x + size, y, x, y + size, x - size, y, style.Stroke, level, colour, false);
                    break;
                case VisorRadarMark.Ship:
                case VisorRadarMark.Camera:
                {
                    float half = size / 2f;
                    Quad(x - half, y - half, x + half, y - half, x + half, y + half, x - half, y + half, style.Stroke, level, colour, false);
                    break;
                }
                case VisorRadarMark.Objective:
                    Circle(x, y, size, 4, style.Stroke, level, colour);
                    break;
                case VisorRadarMark.Enemy:
                    _strokes.Begin();
                    _strokes.Point(x, y - VisorRadarTable.EnemyApex, level);
                    _strokes.Point(x + VisorRadarTable.EnemyHalfWidth, y + VisorRadarTable.EnemyBase, level);
                    _strokes.Point(x - VisorRadarTable.EnemyHalfWidth, y + VisorRadarTable.EnemyBase, level);
                    _strokes.End(style.Stroke, true, colour);
                    _strokes.Line(x, y - VisorRadarTable.EnemyStemTop, x, y + VisorRadarTable.EnemyStemBottom, level,
                        VisorRadarTable.EnemyStemWidth, colour);
                    Circle(x, y + VisorRadarTable.EnemyDotDrop, VisorRadarTable.EnemyDotRadius / 2f, 8, VisorRadarTable.EnemyDotRadius,
                        level, colour);
                    break;
                default: // a teammate's or any other marker's dot
                    Circle(x, y, size / 2f, 8, size, level, colour);
                    break;
            }
        }

        // The self chevron: filled (two triangles meeting at the notch) under its outline with the hot halo.
        private void Chevron(float x, float y, float degrees, float level, Color32 colour)
        {
            float[] p = _chevron;
            VisorRadarModel.Chevron(x, y, degrees, p);
            Color32 fill = colour;
            fill.a = (byte)(ImmersiveStyle.InkAlphaMax * level * 255f + 0.5f);
            Triangle(p[0], p[1], p[2], p[3], p[4], p[5], fill);
            Triangle(p[0], p[1], p[4], p[5], p[6], p[7], fill);
            Quad(p[0], p[1], p[2], p[3], p[4], p[5], p[6], p[7], VisorRadarTable.SelfOutline, level, colour, true);
        }

        private void Quad(float x0, float y0, float x1, float y1, float x2, float y2, float x3, float y3,
            float width, float level, Color32 colour, bool hot)
        {
            _strokes.Begin();
            _strokes.Point(x0, y0, level);
            _strokes.Point(x1, y1, level);
            _strokes.Point(x2, y2, level);
            _strokes.Point(x3, y3, level);
            _strokes.End(width, true, colour, hot ? 1f : 0f);
        }

        // A filled triangle as three columns in x order: its top and bottom run straight between them.
        private void Triangle(float ax, float ay, float bx, float by, float cx, float cy, Color32 colour)
        {
            if (bx < ax)
                Swap(ref ax, ref ay, ref bx, ref by);
            if (cx < bx)
                Swap(ref bx, ref by, ref cx, ref cy);
            if (bx < ax)
                Swap(ref ax, ref ay, ref bx, ref by);
            float across = cx > ax ? ay + (cy - ay) * (bx - ax) / (cx - ax) : ay;
            _strokes.BeginFill(colour);
            _strokes.FillColumn(ax, ay, ay);
            _strokes.FillColumn(bx, Math.Min(by, across), Math.Max(by, across));
            _strokes.FillColumn(cx, cy, cy);
            _strokes.EndFill();
        }

        private static void Swap(ref float ax, ref float ay, ref float bx, ref float by)
        {
            (ax, bx) = (bx, ax);
            (ay, by) = (by, ay);
        }
    }
}
