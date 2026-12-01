using System;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The scan's markers and labels under the Immersive frame, engine-free, in the resting glass plane's frame px (x right,
    /// y down). Each game frame the caller feeds every slot its node, class and measured text widths and the node's point
    /// (<see cref="Feed"/>, <see cref="Widths"/>, <see cref="Point"/>) and the <see cref="View"/>, and <see cref="Advance"/>
    /// reveals each node as the ring passes it and fades it in and out. Once the frame's pose is final the caller gives the
    /// points again, the visor's ink boxes and the picture's usable edge (<see cref="AddInk"/>, <see cref="Edge"/>,
    /// <see cref="AddRim"/>), and <see cref="Place"/> gives each shown label the place it rests at and eases the drawn label
    /// toward it. After construction and <see cref="Resize"/> nothing allocates.
    /// </summary>
    /// <remarks>
    /// A place is a side and a step (<see cref="VisorScanTable.StepPx"/> up); home is step 0 on the right. The distance
    /// between two places is between their texts' starts: the steps' px on one side, and across the marker the text's width
    /// and twice <see cref="VisorScanTable.SideOffset"/> more; of two as near, the one on the same side, then the lower step,
    /// is nearer. A place is clear when the text keeps <see cref="VisorScanTable.InkClear"/> px from every ink box and from
    /// the usable edge, the label box overlaps no label placed before it nor that label's leader, and a stepped label's
    /// leader keeps the same px from the ink and crosses no earlier label. A new label takes the clear place nearest home
    /// with <see cref="VisorScanTable.InkSway"/> px to spare. A label keeps its place while it is clear; once it has not been
    /// for <see cref="VisorScanTable.AwayHold"/> it takes the clear place nearest it with the sway's spare. A label off home
    /// moves one place a frame at most toward home: to the nearest of the places nearer home that have been clear with
    /// <see cref="VisorScanTable.HoldSpare"/> px to spare for <see cref="VisorScanTable.HoldSeconds"/>. With no clear place
    /// the label is not drawn and its marker is; a label that has had a place takes one again only by that same hold, at
    /// the nearest such place to its last, while one that has not had a place yet takes the first clear one at once.
    /// </remarks>
    internal sealed class VisorScanModel
    {
        private const int MaxInk = 32; // ink boxes held; more are ignored
        private const int MaxRim = 80; // rim points held; more are ignored
        private const int Steps = VisorScanTable.MaxStep + 1; // a side's steps, one bit each in a mask
        private const int Places = 2 * Steps;
        private const ulong Every = ulong.MaxValue;
        private const float LeaderReach = VisorScanTable.LeaderWidth / 2f;

        private const int Hidden = 0;
        private const int Waiting = 1; // wanted, not yet passed by the ring
        private const int Showing = 2; // fading in or shown
        private const int Leaving = 3; // fading out

        private struct Slot
        {
            internal int Node, State, Layout;
            internal int Place; // where the label rests: twice the step, plus 1 on the left
            internal bool Fed, InView, Front, Search, TwoLines;
            internal bool Unplaced; // no place is clear: the label is not drawn
            internal bool Seated; // the label has had a place since the node began showing
            internal bool Bad; // the place has not been clear since BadSince
            internal bool Away; // the clear-since times of the slot's places are running
            internal ScanLabelClass Kind;
            internal float X, Y, NameWidth, SecondWidth;
            internal float Time; // Showing: the fade-in's start. Leaving: the fade-out's start
            internal float From; // Leaving: the alpha it left from
            internal float Alpha;
            internal float BadSince;
            internal int DrawnSide; // +1 right, -1 left
            internal float Lift; // the drawn label's steps up
            internal float LabelAlpha; // the drawn label's alpha under the marker's
        }

        private Slot[] _slots;
        private float[] _placed; // this pass's labels: the label box, then the leader's box (left > right without one)
        private float[] _clearSince; // Places a slot: since when each place has been clear with HoldSpare, NaN while not
        private readonly float[] _ink = new float[MaxInk * 4];
        private int _inkCount;
        private bool _edge;
        private float _edgeLeft, _edgeTop, _edgeRight, _edgeBottom;
        private readonly float[] _browX = new float[MaxRim];
        private readonly float[] _browY = new float[MaxRim];
        private readonly float[] _chinX = new float[MaxRim];
        private readonly float[] _chinY = new float[MaxRim];
        private int _rimCount;
        private bool _placedOnce;
        private float _placedAt;

        private float _centreX, _centreY, _gainX = 1f, _gainY = 1f, _aspect = 16f / 9f;
        private bool _pinged;
        private float _pingAt;

        internal VisorScanModel(int slots) => Resize(slots);

        internal int Count => _slots.Length;

        /// <summary>The pool's size changed. Kept slots keep their state; this allocates.</summary>
        internal void Resize(int slots)
        {
            Array.Resize(ref _slots, slots);
            _placed = new float[slots * 8];
            _clearSince = new float[slots * Places];
            for (int i = 0; i < _slots.Length; i++)
                _slots[i].Away = false;
        }

        /// <summary>
        /// The slot's node this frame: 0 for nothing assigned or hidden by the game, else an id that changes when the slot
        /// gets another node, which restarts it from alpha 0. <paramref name="twoLines"/>: a second line (a scrap value or
        /// a sub text) stands under the name (<see cref="VisorScanTable.TwoLines"/>). Class and lines are kept while the node is 0.
        /// </summary>
        internal void Feed(int slot, int node, ScanLabelClass kind, bool twoLines)
        {
            ref Slot s = ref _slots[slot];
            s.Fed = node != 0;
            if (node == 0)
                return;

            if (node != s.Node)
            {
                s.Node = node;
                s.State = Hidden;
                s.Alpha = 0f;
                s.Layout++;
            }

            if (kind != s.Kind || twoLines != s.TwoLines)
            {
                s.Kind = kind;
                s.TwoLines = twoLines;
                s.Layout++;
            }
        }

        /// <summary>The measured widths of the slot's name and second line, on a text change.</summary>
        internal void Widths(int slot, float nameWidth, float secondWidth)
        {
            ref Slot s = ref _slots[slot];
            if (s.NameWidth == nameWidth && s.SecondWidth == secondWidth)
                return;

            s.NameWidth = nameWidth;
            s.SecondWidth = secondWidth;
            s.Layout++;
        }

        /// <summary>The screen centre in frame px, the screen px (of a 1440-high screen) a frame px covers on each axis, and the screen's width over its height.</summary>
        internal void View(float centreX, float centreY, float gainX, float gainY, float aspect)
        {
            _centreX = centreX;
            _centreY = centreY;
            _gainX = gainX;
            _gainY = gainY;
            _aspect = aspect;
        }

        /// <summary>
        /// The gameplay camera's viewport point of the slot's node and its projected point in frame px, not clamped to the
        /// picture. In front of the camera (z &gt; 0) the point is kept wherever it lands, so a node leaving the view fades
        /// where its point goes; behind the camera the node hides at once and its last point is kept.
        /// </summary>
        internal void Point(int slot, float u, float v, float z, float x, float y)
        {
            ref Slot s = ref _slots[slot];
            s.InView = InView(u, v, z);
            s.Front = z > 0f;
            if (s.Front && float.IsFinite(x) && float.IsFinite(y))
            {
                s.X = x;
                s.Y = y;
            }
        }

        /// <summary>In front of the camera (z &gt; 0) and inside the viewport, edges included; a number that is not a number is out.</summary>
        internal static bool InView(float u, float v, float z) => z > 0f && u >= 0f && u <= 1f && v >= 0f && v <= 1f;

        internal void ClearInk() => _inkCount = 0;

        /// <summary>A visor ink box, frame px, with no margin: a label keeps <see cref="VisorScanTable.InkClear"/> px from it.</summary>
        internal void AddInk(float left, float top, float right, float bottom)
        {
            if (_inkCount == MaxInk)
                return;

            int at = _inkCount++ * 4;
            _ink[at] = left;
            _ink[at + 1] = top;
            _ink[at + 2] = right;
            _ink[at + 3] = bottom;
        }

        /// <summary>The picture's box, frame px, and no rim points yet: a label keeps <see cref="VisorScanTable.InkClear"/> px inside it.</summary>
        internal void Edge(float left, float top, float right, float bottom)
        {
            _edge = true;
            _edgeLeft = left;
            _edgeTop = top;
            _edgeRight = right;
            _edgeBottom = bottom;
            _rimCount = 0;
        }

        /// <summary>
        /// The next point of the helmet rim's two lines, left to right, frame px: the brow above the picture (a label keeps
        /// <see cref="VisorScanTable.InkClear"/> px under it) and the chin below (a label keeps as much over it).
        /// </summary>
        internal void AddRim(float browX, float browY, float chinX, float chinY)
        {
            if (_rimCount == MaxRim)
                return;

            _browX[_rimCount] = browX;
            _browY[_rimCount] = browY;
            _chinX[_rimCount] = chinX;
            _chinY[_rimCount] = chinY;
            _rimCount++;
        }

        /// <summary>The scan's ping: the ring starts at <paramref name="now"/>.</summary>
        internal void Ping(float now)
        {
            _pinged = true;
            _pingAt = now;
        }

        /// <summary>A node shows or fades, or the ring runs: something must be placed. Set by <see cref="Advance"/>.</summary>
        internal bool Active { get; private set; }

        internal float Alpha(int slot) => _slots[slot].Alpha;

        internal float X(int slot) => _slots[slot].X;

        internal float Y(int slot) => _slots[slot].Y;

        internal ScanLabelClass Kind(int slot) => _slots[slot].Kind;

        internal bool TwoLines(int slot) => _slots[slot].TwoLines;

        /// <summary>The resting place's side: +1 right of the marker, -1 left.</summary>
        internal int Side(int slot) => SideOf(_slots[slot].Place);

        /// <summary>The resting place's step: 0 beside the marker; each step is <see cref="VisorScanTable.StepPx"/> up.</summary>
        internal int Step(int slot) => _slots[slot].Place >> 1;

        /// <summary>False while no place is clear: the label is not drawn, its marker is.</summary>
        internal bool Placed(int slot) => !_slots[slot].Unplaced;

        /// <summary>The drawn label's side: +1 right of the marker, -1 left.</summary>
        internal int DrawnSide(int slot) => _slots[slot].DrawnSide;

        /// <summary>The drawn label's steps up, a fraction while it slides.</summary>
        internal float Lift(int slot) => _slots[slot].Lift;

        /// <summary>The drawn label's alpha under the marker's: 0 while it has no place, and through a change of side.</summary>
        internal float LabelAlpha(int slot) => _slots[slot].LabelAlpha;

        /// <summary>The node's last point was in front of the camera.</summary>
        internal bool Front(int slot) => _slots[slot].Front;

        /// <summary>The node's last point was in the view.</summary>
        internal bool Seen(int slot) => _slots[slot].InView;

        /// <summary>The node is wanted and the ring has not passed it yet.</summary>
        internal bool Waits(int slot) => _slots[slot].State == Waiting;

        /// <summary>Bumps when the slot's node, class, line count or widths changed; never for a move or a change of place.</summary>
        internal int Layout(int slot) => _slots[slot].Layout;

        internal bool RingShown(float now) => _pinged && now >= _pingAt && now - _pingAt < VisorScanTable.SweepSeconds;

        /// <summary>The ring's radius in screen px: linear from <see cref="VisorScanTable.SweepFromRadius"/> to the screen's half diagonal.</summary>
        internal float RingRadius(float now) =>
            VisorScanTable.SweepFromRadius + (VisorScanTable.HalfDiagonal(_aspect) - VisorScanTable.SweepFromRadius) * Progress(now);

        /// <summary>The ring's level while it shows, 0 otherwise.</summary>
        internal float RingLevel(float now) => RingShown(now) ? VisorScanTable.SweepLevel * (1f - Progress(now)) : 0f;

        private float Progress(float now) => Clamp01((now - _pingAt) / VisorScanTable.SweepSeconds);

        /// <summary>
        /// The box of the slot's drawn ink, frame px: its marker and, while its label shows, the label's text and leader where
        /// they are drawn. False while the node is not drawn, and while it is out of the view: a node fading out there
        /// stands at its projected point, which may lie any distance off the picture.
        /// </summary>
        internal bool InkBox(int slot, out float left, out float top, out float right, out float bottom)
        {
            ref Slot s = ref _slots[slot];
            const float reach = VisorScanTable.MarkerReach;
            left = s.X - reach;
            top = s.Y - reach;
            right = s.X + reach;
            bottom = s.Y + reach;
            if (!(s.Alpha > 0f) || !s.InView)
                return false;
            if (s.LabelAlpha > 0f)
            {
                // The leader runs between the marker and the text's middle, inside the box around both.
                VisorScanTable.TextBox(s.DrawnSide, Width(ref s), s.TwoLines, s.Lift, out float textLeft, out float textTop, out float textRight, out float textBottom);
                left = Math.Min(left, s.X + textLeft);
                top = Math.Min(top, s.Y + textTop);
                right = Math.Max(right, s.X + textRight);
                bottom = Math.Max(bottom, s.Y + textBottom);
            }

            return true;
        }

        /// <summary>Moves the scan on to <paramref name="now"/>: reveals and fades; a node behind the camera hides at once.</summary>
        internal void Advance(float now)
        {
            bool ring = RingShown(now);
            float radius = ring ? RingRadius(now) : 0f;
            bool active = ring;
            for (int i = 0; i < _slots.Length; i++)
            {
                ref Slot s = ref _slots[i];
                bool want = s.Fed && s.InView;
                if (!s.Front)
                    s.State = Hidden;
                else if (s.State == Hidden && want)
                {
                    s.State = Waiting;
                    s.Search = true;
                }

                if (s.State == Waiting)
                {
                    if (!want)
                        s.State = Hidden;
                    else if (!ring || RingDistance(ref s) <= radius)
                    {
                        s.State = Showing;
                        s.Time = now;
                    }
                }
                else if (s.State == Showing && !want)
                {
                    s.From = FadeIn(ref s, now);
                    s.Time = now;
                    s.State = Leaving;
                }
                else if (s.State == Leaving && want)
                {
                    s.Time = now - FadeOut(ref s, now) * VisorScanTable.NodeFadeIn;
                    s.State = Showing;
                }

                if (s.State == Showing)
                    s.Alpha = FadeIn(ref s, now);
                else if (s.State == Leaving)
                {
                    s.Alpha = FadeOut(ref s, now);
                    if ((now - s.Time) / VisorScanTable.NodeFadeOut >= 1f)
                        s.State = Hidden;
                }
                else
                    s.Alpha = 0f;

                if (s.State != Hidden)
                    active = true;
            }

            Active = active;
        }

        /// <summary>
        /// Places the shown labels at <paramref name="now"/> in slot order, against the points, ink and edge given since the
        /// last call, and eases each drawn label toward its place. A node behind the camera hides at once. A leaving label
        /// stays where it is drawn and is in no one's way.
        /// </summary>
        internal void Place(float now)
        {
            float elapsed = _placedOnce && now > _placedAt ? now - _placedAt : 0f;
            _placedOnce = true;
            _placedAt = now;
            int placed = 0;
            for (int i = 0; i < _slots.Length; i++)
            {
                ref Slot s = ref _slots[i];
                if (!s.Front && s.State != Hidden)
                {
                    s.State = Hidden;
                    s.Alpha = 0f;
                }

                if (s.State != Showing)
                    continue;

                Settle(ref s, i, now, placed);
                Ease(ref s, elapsed);
                if (!s.Unplaced)
                    Keep(ref s, placed++);
            }
        }

        private static float FadeIn(ref Slot s, float now) => Clamp01((now - s.Time) / VisorScanTable.NodeFadeIn);

        private static float FadeOut(ref Slot s, float now) => s.From * (1f - Clamp01((now - s.Time) / VisorScanTable.NodeFadeOut));

        private float RingDistance(ref Slot s)
        {
            float dx = (s.X - _centreX) * _gainX;
            float dy = (s.Y - _centreY) * _gainY;
            return MathF.Sqrt(dx * dx + dy * dy);
        }

        // ----------------------------------------------------------------------------------------------- places

        // The label's resting place: the clear one nearest home for a new label, the clear one nearest its last for a label
        // that has had none yet, kept while clear, left for the nearest clear one once bad for AwayHold, and moved back
        // toward home while clear; a label that lost every place takes one again only once it has stayed clear.
        private void Settle(ref Slot s, int slot, float now, int placed)
        {
            if (s.Search)
            {
                s.Search = false;
                s.Seated = false;
                Take(ref s, Nearest(ref s, placed, 0));
                s.DrawnSide = SideOf(s.Place);
                s.Lift = s.Place >> 1;
                s.LabelAlpha = s.Unplaced ? 0f : 1f;
                return;
            }

            if (s.Unplaced)
            {
                if (!s.Seated)
                    Take(ref s, Nearest(ref s, placed, s.Place));
                else
                {
                    int held = Held(ref s, slot, now, placed, float.MaxValue);
                    if (held >= 0)
                        Take(ref s, held);
                }

                return;
            }

            if (Has(Blocked(ref s, SideOf(s.Place), placed, 0f, 0f), s.Place >> 1))
            {
                if (!s.Bad)
                {
                    s.Bad = true;
                    s.BadSince = now;
                }

                if (now - s.BadSince >= VisorScanTable.AwayHold)
                    Take(ref s, Nearest(ref s, placed, s.Place));
                return;
            }

            s.Bad = false;
            if (s.Place == 0)
                s.Away = false;
            else
            {
                int nearer = Held(ref s, slot, now, placed, Distance(ref s, s.Place, 0));
                if (nearer >= 0)
                    s.Place = nearer;
            }
        }

        // The label rests at place, or has none (-1) and keeps its last.
        private static void Take(ref Slot s, int place)
        {
            s.Bad = false;
            s.Away = false;
            s.Unplaced = place < 0;
            if (place >= 0)
            {
                s.Place = place;
                s.Seated = true;
            }
        }

        // The place nearest from that is clear with the sway's spare, or -1.
        private int Nearest(ref Slot s, int placed, int from)
        {
            ulong right = Blocked(ref s, 1, placed, VisorScanTable.InkSway, 0f);
            ulong left = Blocked(ref s, -1, placed, VisorScanTable.InkSway, 0f);
            if ((right & left) == Every)
                return -1;

            int best = -1;
            float bestDistance = float.MaxValue;
            for (int place = 0; place < Places; place++)
            {
                if (Has((place & 1) == 0 ? right : left, place >> 1))
                    continue;

                float distance = Distance(ref s, place, from);
                if (Nearer(place, distance, best, bestDistance, from))
                {
                    best = place;
                    bestDistance = distance;
                }
            }

            return best;
        }

        // How long each of the slot's places has been clear with HoldSpare, and the one nearest the label's last place among
        // those nearer home than within (squared distance) that have been for HoldSeconds, or -1.
        private int Held(ref Slot s, int slot, float now, int placed, float within)
        {
            ulong right = Blocked(ref s, 1, placed, VisorScanTable.HoldSpare, VisorScanTable.HoldSpare);
            ulong left = Blocked(ref s, -1, placed, VisorScanTable.HoldSpare, VisorScanTable.HoldSpare);
            int at = slot * Places;
            if (!s.Away)
            {
                s.Away = true;
                for (int place = 0; place < Places; place++)
                    _clearSince[at + place] = float.NaN;
            }

            int best = -1;
            float bestDistance = float.MaxValue;
            for (int place = 0; place < Places; place++)
            {
                if (Has((place & 1) == 0 ? right : left, place >> 1))
                {
                    _clearSince[at + place] = float.NaN;
                    continue;
                }

                if (float.IsNaN(_clearSince[at + place]))
                    _clearSince[at + place] = now;
                if (!(Distance(ref s, place, 0) < within) || now - _clearSince[at + place] < VisorScanTable.HoldSeconds)
                    continue;

                float distance = Distance(ref s, place, s.Place);
                if (Nearer(place, distance, best, bestDistance, s.Place))
                {
                    best = place;
                    bestDistance = distance;
                }
            }

            return best;
        }

        // Nearer, or as near and on the side of from; places come in step order, so the lower step wins the rest.
        private static bool Nearer(int place, float distance, int best, float bestDistance, int from) =>
            distance < bestDistance
            || (distance == bestDistance && best >= 0 && SideOf(place) == SideOf(from) && SideOf(best) != SideOf(from));

        // Between the texts' starts at two places, squared.
        private static float Distance(ref Slot s, int a, int b)
        {
            float across = SideOf(a) == SideOf(b) ? 0f : 2f * VisorScanTable.SideOffset + Width(ref s);
            float up = VisorScanTable.StepPx * ((a >> 1) - (b >> 1));
            return across * across + up * up;
        }

        // The steps on side at which the label is not clear, bit k for step k: its text within InkClear plus inkSpare of an
        // ink box or the usable edge, its label box overlapping an earlier label's box or leader grown by labelSpare, or its
        // leader within InkClear plus inkSpare of an ink box or overlapping an earlier label's box grown by labelSpare.
        private ulong Blocked(ref Slot s, int side, int placed, float inkSpare, float labelSpare)
        {
            VisorScanTable.TextBox(side, Width(ref s), s.TwoLines, 0f, out float left, out float top, out float right, out float bottom);
            left += s.X;
            top += s.Y;
            right += s.X;
            bottom += s.Y;
            VisorScanTable.Leader(side, s.TwoLines, 0f, out float fromX, out float fromY, out float toX, out float toY);
            float leaderLeft = s.X + Math.Min(fromX, toX) - LeaderReach;
            float leaderRight = s.X + Math.Max(fromX, toX) + LeaderReach;
            float leaderFrom = s.Y + fromY;
            float leaderEnd = s.Y + toY;

            float ink = VisorScanTable.InkClear + inkSpare;
            ulong blocked = _edge ? EdgeSteps(left, top, right, bottom, ink) : 0UL;
            for (int i = 0; i < _inkCount; i++)
            {
                int at = i * 4;
                float boxLeft = _ink[at], boxTop = _ink[at + 1], boxRight = _ink[at + 2], boxBottom = _ink[at + 3];
                blocked |= TextSteps(left, top, right, bottom, boxLeft, boxTop, boxRight, boxBottom, ink)
                    | LeaderSteps(leaderLeft, leaderRight, leaderFrom, leaderEnd, boxLeft, boxTop, boxRight, boxBottom, ink);
            }

            float label = VisorScanTable.BoxGrow + labelSpare;
            for (int i = 0; i < placed; i++)
            {
                int at = i * 8;
                float boxLeft = _placed[at], boxTop = _placed[at + 1], boxRight = _placed[at + 2], boxBottom = _placed[at + 3];
                blocked |= TextSteps(left, top, right, bottom, boxLeft, boxTop, boxRight, boxBottom, label)
                    | LeaderSteps(leaderLeft, leaderRight, leaderFrom, leaderEnd, boxLeft, boxTop, boxRight, boxBottom, labelSpare);
                if (_placed[at + 4] <= _placed[at + 6])
                    blocked |= TextSteps(left, top, right, bottom, _placed[at + 4], _placed[at + 5], _placed[at + 6], _placed[at + 7], label);
            }

            return blocked;
        }

        // The steps at which a text box (given at step 0, rising StepPx a step) comes within clear px of a box.
        private static ulong TextSteps(float left, float top, float right, float bottom,
            float boxLeft, float boxTop, float boxRight, float boxBottom, float clear)
        {
            if (!(left < boxRight + clear && right > boxLeft - clear))
                return 0UL;

            return Range(StepAbove(top - boxBottom - clear) + 1, StepBelow(bottom - boxTop + clear) - 1);
        }

        // The steps from 1 at which a leader comes within clear px of a box: it spans left to right, from y at the marker to
        // end y at the text (given at step 0, rising StepPx a step), LeaderReach thick.
        private static ulong LeaderSteps(float left, float right, float from, float end,
            float boxLeft, float boxTop, float boxRight, float boxBottom, float clear)
        {
            if (!(left < boxRight + clear && right > boxLeft - clear))
                return 0UL;

            float near = clear + LeaderReach;
            int first = from < boxBottom + near ? 1 : StepAbove(end - boxBottom - near) + 1;
            int last = from > boxTop - near ? VisorScanTable.MaxStep : StepBelow(end - boxTop + near) - 1;
            return Range(Math.Max(first, 1), last);
        }

        // The steps at which a text box (given at step 0) keeps less than clear px inside the picture, under the brow over
        // the text's width and over the chin.
        private ulong EdgeSteps(float left, float top, float right, float bottom, float clear)
        {
            if (left < _edgeLeft + clear || right > _edgeRight - clear)
                return Every;

            float high = _edgeTop;
            float low = _edgeBottom;
            if (_rimCount > 0)
            {
                high = Math.Max(high, RimExtent(_browX, _browY, left, right, true));
                low = Math.Min(low, RimExtent(_chinX, _chinY, left, right, false));
            }

            return Range(StepAbove(top - high - clear) + 1, VisorScanTable.MaxStep) | Range(0, StepBelow(bottom - low + clear) - 1);
        }

        // A rim line's lowest point over left to right for the brow, its highest for the chin.
        private float RimExtent(float[] xs, float[] ys, float left, float right, bool brow)
        {
            float a = RimAt(xs, ys, left);
            float b = RimAt(xs, ys, right);
            float extent = brow ? Math.Max(a, b) : Math.Min(a, b);
            for (int i = 0; i < _rimCount; i++)
            {
                if (xs[i] > left && xs[i] < right)
                    extent = brow ? Math.Max(extent, ys[i]) : Math.Min(extent, ys[i]);
            }

            return extent;
        }

        private float RimAt(float[] xs, float[] ys, float x)
        {
            if (x <= xs[0])
                return ys[0];

            for (int i = 1; i < _rimCount; i++)
            {
                if (x <= xs[i])
                {
                    float span = xs[i] - xs[i - 1];
                    return span > 0f ? ys[i - 1] + (ys[i] - ys[i - 1]) * (x - xs[i - 1]) / span : ys[i];
                }
            }

            return ys[_rimCount - 1];
        }

        // The label's box and its leader's box at its place, in the way of the labels placed after it.
        private void Keep(ref Slot s, int index)
        {
            int at = index * 8;
            int side = SideOf(s.Place);
            int step = s.Place >> 1;
            VisorScanTable.LabelBox(side, Width(ref s), s.TwoLines, step, out float left, out float top, out float right, out float bottom);
            _placed[at] = s.X + left;
            _placed[at + 1] = s.Y + top;
            _placed[at + 2] = s.X + right;
            _placed[at + 3] = s.Y + bottom;
            if (step > 0)
            {
                VisorScanTable.Leader(side, s.TwoLines, step, out float fromX, out float fromY, out float toX, out float toY);
                _placed[at + 4] = s.X + Math.Min(fromX, toX) - LeaderReach;
                _placed[at + 5] = s.Y + Math.Min(fromY, toY) - LeaderReach;
                _placed[at + 6] = s.X + Math.Max(fromX, toX) + LeaderReach;
                _placed[at + 7] = s.Y + Math.Max(fromY, toY) + LeaderReach;
            }
            else
            {
                _placed[at + 4] = 1f;
                _placed[at + 6] = 0f;
            }
        }

        // The drawn label toward its place: on its side it slides at MoveSpeed; to change side, or with no place, it fades
        // out, jumps while unseen, and fades in at its place.
        private static void Ease(ref Slot s, float elapsed)
        {
            int side = SideOf(s.Place);
            int step = s.Place >> 1;
            float target = s.Unplaced || s.DrawnSide != side ? 0f : 1f;
            s.LabelAlpha = Toward(s.LabelAlpha, target, elapsed / VisorScanTable.LabelFade);
            if (s.LabelAlpha == 0f)
            {
                s.DrawnSide = side;
                s.Lift = step;
            }
            else if (s.DrawnSide == side)
                s.Lift = Toward(s.Lift, step, elapsed * VisorScanTable.MoveSpeed / VisorScanTable.StepPx);
        }

        private static float Toward(float value, float target, float most) =>
            value < target ? Math.Min(target, value + most) : Math.Max(target, value - most);

        private static float Width(ref Slot s) => s.TwoLines ? Math.Max(s.NameWidth, s.SecondWidth) : s.NameWidth;

        private static int SideOf(int place) => (place & 1) == 0 ? 1 : -1;

        private static bool Has(ulong steps, int step) => ((steps >> step) & 1UL) != 0UL;

        // Steps first to last as bits, clipped to 0 to MaxStep.
        private static ulong Range(int first, int last)
        {
            if (first < 0)
                first = 0;
            if (last > VisorScanTable.MaxStep)
                last = VisorScanTable.MaxStep;
            if (first > last)
                return 0UL;

            int count = last - first + 1;
            return (count == Steps ? Every : (1UL << count) - 1UL) << first;
        }

        // The whole steps in px, rounded down and up, held between -1 and Steps + 1.
        private static int StepAbove(float px)
        {
            float steps = px / VisorScanTable.StepPx;
            return !(steps > -1f) ? -1 : steps > Steps ? Steps : (int)MathF.Floor(steps);
        }

        private static int StepBelow(float px)
        {
            float steps = px / VisorScanTable.StepPx;
            return !(steps > -1f) ? -1 : steps > Steps ? Steps + 1 : (int)MathF.Ceiling(steps);
        }

        private static float Clamp01(float value) => value < 0f ? 0f : value > 1f ? 1f : value;
    }

    /// <summary>
    /// Where the HUD light lies over each drawn node of the scan, engine-free, in the glass plane's frame px. A node's box is
    /// its ink's box (<see cref="VisorScanModel.InkBox"/> carried onto the plane) grown by <see cref="VisorScanTable.LightPad"/>;
    /// its light lies over that box grown by <see cref="VisorScanTable.LightSlack"/> and snapped outward to
    /// <see cref="VisorScanTable.LightSnap"/>, and is laid again only once the box is no longer inside it. Each frame
    /// <see cref="Decide"/> lays at most <see cref="VisorScanTable.LightMovesPerFrame"/> lights: nodes with none first, then
    /// the ones whose boxes stick out furthest. After construction and <see cref="Resize"/> nothing allocates.
    /// </summary>
    internal sealed class VisorScanLights
    {
        private float[] _want = Array.Empty<float>(); // this frame's padded box, 4 a slot
        private float[] _lit = Array.Empty<float>(); // the laid light's box, 4 a slot
        private bool[] _wanted = Array.Empty<bool>();
        private bool[] _shown = Array.Empty<bool>();
        private readonly int[] _laid = new int[VisorScanTable.LightMovesPerFrame];

        internal VisorScanLights(int slots) => Resize(slots);

        internal int Count => _shown.Length;

        /// <summary>The pool's size changed. Kept slots keep their lights; this allocates.</summary>
        internal void Resize(int slots)
        {
            Array.Resize(ref _want, slots * 4);
            Array.Resize(ref _lit, slots * 4);
            Array.Resize(ref _wanted, slots);
            Array.Resize(ref _shown, slots);
        }

        /// <summary>
        /// The slot's ink box this frame, frame px; false, wanting nothing, for a box no light should cover: one with an edge
        /// that is not a finite number, or wider or taller than the picture (the caller then drops the slot).
        /// </summary>
        internal bool Want(int slot, float left, float top, float right, float bottom)
        {
            if (!(float.IsFinite(left) && float.IsFinite(top) && float.IsFinite(right) && float.IsFinite(bottom)
                && right - left <= VisorFrameRim.FrameWidth && bottom - top <= VisorFrameRim.FrameHeight))
                return false;

            const float pad = VisorScanTable.LightPad;
            int at = slot * 4;
            _want[at] = left - pad;
            _want[at + 1] = top - pad;
            _want[at + 2] = right + pad;
            _want[at + 3] = bottom + pad;
            _wanted[slot] = true;
            return true;
        }

        /// <summary>The slot draws nothing: true when it had a light, which the caller takes away.</summary>
        internal bool Drop(int slot)
        {
            _wanted[slot] = false;
            bool shown = _shown[slot];
            _shown[slot] = false;
            return shown;
        }

        /// <summary>The HUD light went away and every light with it.</summary>
        internal void Forget()
        {
            Array.Clear(_wanted, 0, _wanted.Length);
            Array.Clear(_shown, 0, _shown.Length);
        }

        /// <summary>Lays this frame's lights and returns how many (<see cref="Laid"/> names them); this frame's boxes are then forgotten.</summary>
        internal int Decide()
        {
            int count = 0;
            while (count < _laid.Length)
            {
                int pick = -1;
                float most = 0f;
                for (int i = 0; i < _wanted.Length; i++)
                {
                    if (!_wanted[i])
                        continue;

                    float sticks = Out(i);
                    if (sticks > most)
                    {
                        most = sticks;
                        pick = i;
                    }
                }

                if (pick < 0)
                    break;
                Lay(pick);
                _laid[count++] = pick;
            }

            Array.Clear(_wanted, 0, _wanted.Length);
            return count;
        }

        /// <summary>The slot of this frame's <paramref name="index"/>th laid light.</summary>
        internal int Laid(int index) => _laid[index];

        internal bool Lit(int slot) => _shown[slot];

        /// <summary>The slot's light's box, frame px.</summary>
        internal void Box(int slot, out float left, out float top, out float right, out float bottom)
        {
            int at = slot * 4;
            left = _lit[at];
            top = _lit[at + 1];
            right = _lit[at + 2];
            bottom = _lit[at + 3];
        }

        // How far the slot's box sticks out of its light, the most of its four sides; everything while it has none.
        private float Out(int slot)
        {
            if (!_shown[slot])
                return float.MaxValue;

            int at = slot * 4;
            return Math.Max(Math.Max(_lit[at] - _want[at], _lit[at + 1] - _want[at + 1]),
                Math.Max(_want[at + 2] - _lit[at + 2], _want[at + 3] - _lit[at + 3]));
        }

        private void Lay(int slot)
        {
            const float slack = VisorScanTable.LightSlack;
            const float snap = VisorScanTable.LightSnap;
            int at = slot * 4;
            _lit[at] = MathF.Floor((_want[at] - slack) / snap) * snap;
            _lit[at + 1] = MathF.Floor((_want[at + 1] - slack) / snap) * snap;
            _lit[at + 2] = MathF.Ceiling((_want[at + 2] + slack) / snap) * snap;
            _lit[at + 3] = MathF.Ceiling((_want[at + 3] + slack) / snap) * snap;
            _shown[slot] = true;
        }
    }

    /// <summary>
    /// A map from one plane to another as seen through one eye (a homography), engine-free, frame px: <see cref="Fit"/>
    /// builds it from where a rectangle's four corners land; <see cref="Map"/> carries a point, <see cref="MapBox"/> a box to
    /// the box around its four carried corners, and <see cref="Inverse"/> carries back.
    /// </summary>
    internal readonly struct VisorPlaneMap
    {
        private readonly double _a, _b, _c, _d, _e, _f, _g, _h, _i;

        private VisorPlaneMap(double a, double b, double c, double d, double e, double f, double g, double h, double i)
        {
            _a = a;
            _b = b;
            _c = c;
            _d = d;
            _e = e;
            _f = f;
            _g = g;
            _h = h;
            _i = i;
        }

        internal static VisorPlaneMap Identity => new VisorPlaneMap(1.0, 0.0, 0.0, 0.0, 1.0, 0.0, 0.0, 0.0, 1.0);

        /// <summary>
        /// The map that takes (0, 0), (<paramref name="width"/>, 0), (<paramref name="width"/>, <paramref name="height"/>) and
        /// (0, <paramref name="height"/>) to the four points in that order; the identity when they make no quad.
        /// </summary>
        internal static VisorPlaneMap Fit(float width, float height,
            float x0, float y0, float x1, float y1, float x2, float y2, float x3, float y3)
        {
            double sx = (double)x0 - x1 + x2 - x3;
            double sy = (double)y0 - y1 + y2 - y3;
            double dx1 = (double)x1 - x2;
            double dx2 = (double)x3 - x2;
            double dy1 = (double)y1 - y2;
            double dy2 = (double)y3 - y2;
            double den = dx1 * dy2 - dx2 * dy1;
            if (!(Math.Abs(den) > 1e-9) || !(width > 0f) || !(height > 0f))
                return Identity;

            double g = (sx * dy2 - dx2 * sy) / den;
            double h = (dx1 * sy - sx * dy1) / den;
            return new VisorPlaneMap(
                (x1 - x0 + g * x1) / width, (x3 - x0 + h * x3) / height, x0,
                (y1 - y0 + g * y1) / width, (y3 - y0 + h * y3) / height, y0,
                g / width, h / height, 1.0);
        }

        internal void Map(float x, float y, out float mappedX, out float mappedY)
        {
            double w = _g * x + _h * y + _i;
            mappedX = (float)((_a * x + _b * y + _c) / w);
            mappedY = (float)((_d * x + _e * y + _f) / w);
        }

        internal void MapBox(float left, float top, float right, float bottom,
            out float mappedLeft, out float mappedTop, out float mappedRight, out float mappedBottom)
        {
            Map(left, top, out float x0, out float y0);
            Map(right, top, out float x1, out float y1);
            Map(right, bottom, out float x2, out float y2);
            Map(left, bottom, out float x3, out float y3);
            mappedLeft = Math.Min(Math.Min(x0, x1), Math.Min(x2, x3));
            mappedTop = Math.Min(Math.Min(y0, y1), Math.Min(y2, y3));
            mappedRight = Math.Max(Math.Max(x0, x1), Math.Max(x2, x3));
            mappedBottom = Math.Max(Math.Max(y0, y1), Math.Max(y2, y3));
        }

        /// <summary>The map back (its adjugate, scaled to a last coefficient of 1 where it can be).</summary>
        internal VisorPlaneMap Inverse()
        {
            double a = _e * _i - _f * _h, b = _c * _h - _b * _i, c = _b * _f - _c * _e;
            double d = _f * _g - _d * _i, e = _a * _i - _c * _g, f = _c * _d - _a * _f;
            double g = _d * _h - _e * _g, h = _b * _g - _a * _h, i = _a * _e - _b * _d;
            return i != 0.0
                ? new VisorPlaneMap(a / i, b / i, c / i, d / i, e / i, f / i, g / i, h / i, 1.0)
                : new VisorPlaneMap(a, b, c, d, e, f, g, h, i);
        }
    }
}
