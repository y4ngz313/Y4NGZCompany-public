using System;
using System.Collections.Generic;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>
    /// The drop-off rows: up to <see cref="MaxShown"/> rows stacked upward from a bottom, the newest lowest, each on
    /// <see cref="HudPickupRowTimeline"/>, written to an <see cref="IHudPickupRowSink"/> that owns one pooled object per
    /// row. Rows wait their turn: a post shows once fewer rows stay (hold an object and have not started their exit) than
    /// the lane fits and an object is free, and until then it waits, behind every earlier post; a post never cuts a row
    /// short. A new row slides the older rows one pitch up before it reveals. A lane (the floor the rows must stay above
    /// and the ceiling they must stay below) moves the bottom and caps how many rows fit; when it shrinks, the oldest
    /// revealed rows leave early and a row that has not revealed yet goes back to the front of the wait. Engine-free and
    /// allocation-free per frame: only a row taking its turn (in <see cref="Post"/>, <see cref="Advance"/> or
    /// <see cref="SetLane"/>) builds its texts, and a wait longer than <see cref="WaitingCapacity"/> grows its list.
    /// </summary>
    internal sealed class HudPickupRowStack
    {
        internal const int MaxShown = 4;

        /// <summary>The row objects: <see cref="MaxShown"/> staying and one leaving.</summary>
        internal const int PoolSize = 5;

        /// <summary>The waiting posts held without allocating: the stock display's queue of 17 and its three boxes.</summary>
        internal const int WaitingCapacity = 20;

        internal const float RowHeight = 48f;

        /// <summary>The distance from one row's bottom to the next row's.</summary>
        internal const float Pitch = 60f;

        /// <summary>The clear distance kept to the lane's floor and ceiling.</summary>
        internal const float LaneGap = 20f;

        /// <summary>The offset of the fourth row's top when the stack sits on its base.</summary>
        internal const float LaneTop4 = RowHeight + (MaxShown - 1) * Pitch;

        private const string HeadLabel = "[ACQUIRED]";

        private const int Unwritten = int.MinValue;

        private readonly Func<float> _clock;
        private readonly float _headAlpha;
        private readonly float _dim;
        private readonly Row[] _rows = new Row[PoolSize];
        private readonly List<HudPickupRowItem> _waiting = new List<HudPickupRowItem>(WaitingCapacity);

        private int _occupied;
        private int _posts;
        private float _laneFloor = float.NaN;
        private float _laneCeiling = float.NaN;
        private float _bottom;
        private int _capacity = MaxShown;

        /// <param name="clock">Seconds on the clock the rows run on (unscaled game time).</param>
        /// <param name="headAlpha">The alpha of the header's first run.</param>
        /// <param name="dim">The factor of every dim run and of every unlocked glyph, and the alpha of a swapping or tool barcode.</param>
        internal HudPickupRowStack(Func<float> clock, float headAlpha, float dim)
        {
            _clock = clock;
            _headAlpha = headAlpha;
            _dim = dim;
            for (int i = 0; i < PoolSize; i++)
                _rows[i] = new Row(i);
        }

        /// <summary>The rows that hold an object: shown, waiting for their reveal, or leaving.</summary>
        internal int ShownCount => _occupied;

        /// <summary>The posts that wait for a row.</summary>
        internal int WaitingCount => _waiting.Count;

        /// <summary>
        /// Sets the lane in px above the rows' anchor (y up); NaN is none. The bottom is the floor plus <see cref="LaneGap"/> (never
        /// below the anchor), and the rows stay <see cref="LaneGap"/> under the ceiling and under the fourth row's top.
        /// </summary>
        internal void SetLane(float floorTop, float ceilingBottom)
        {
            if (Same(floorTop, _laneFloor) && Same(ceilingBottom, _laneCeiling))
                return;

            _laneFloor = floorTop;
            _laneCeiling = ceilingBottom;
            _bottom = float.IsNaN(floorTop) ? 0f : Math.Max(0f, floorTop + LaneGap);
            float topLimit = float.IsNaN(ceilingBottom) ? LaneTop4 : Math.Min(LaneTop4, ceilingBottom - LaneGap);
            int fit = (int)Math.Floor((topLimit - _bottom - RowHeight) / Pitch) + 1;
            _capacity = fit < 0 ? 0 : fit > MaxShown ? MaxShown : fit;

            float now = _clock();
            EnforceCapacity(now);
            ServeWaiting(now);
            Retarget(now);
        }

        /// <summary>
        /// A new row, behind every post still waiting. It takes an object as soon as it fits; a row that takes one while
        /// others hold one reveals once they slid one pitch up, a lone row at once.
        /// </summary>
        internal void Post(in HudPickupRowItem item)
        {
            _waiting.Add(item);
            float now = _clock();
            if (ServeWaiting(now))
                Retarget(now);
        }

        /// <summary>
        /// Frees the rows that are gone and gives their turn to the waiting posts, then writes whatever changed since the
        /// last call. True while any row holds an object or a post waits.
        /// </summary>
        internal bool Advance(IHudPickupRowSink sink)
        {
            float now = _clock();
            if (ServeWaiting(now))
                Retarget(now);

            for (int i = 0; i < _rows.Length; i++)
            {
                Row row = _rows[i];
                int stage = row.Occupied ? HudPickupRowTimeline.Stage(row.A, row.E, now) : HudPickupRowTimeline.Gone;
                if (stage == HudPickupRowTimeline.Gone || stage == HudPickupRowTimeline.Waiting)
                    Hide(sink, row);
                else
                    Write(sink, row, stage, now);
            }

            return _occupied > 0 || _waiting.Count > 0;
        }

        /// <summary>Hides every shown row at once, with no exit, and forgets every row and every waiting post. The lane stays.</summary>
        internal void Clear(IHudPickupRowSink sink)
        {
            for (int i = 0; i < _rows.Length; i++)
            {
                Row row = _rows[i];
                row.Occupied = false;
                Hide(sink, row);
            }

            _occupied = 0;
            _waiting.Clear();
        }

        private void Fill(Row row, in HudPickupRowItem item, float now, float a)
        {
            _posts++;
            int seed = _posts * 4;

            row.Occupied = true;
            row.Item = item;
            row.Seq = _posts;
            row.A = a;
            row.E = HudPickupRowTimeline.ExitStart(a);
            row.Seed = seed;
            row.Barcode = item.Barcode;
            row.DimBarcode = item.Value == HudPickupRowItem.NoValue;
            row.Small = item.SmallName;
            row.From = _bottom;
            row.To = _bottom;
            row.SlideStart = now;

            HudPickupRowItem.BeginLines(item, HeadLabel, _headAlpha, _dim, row.Head, row.Name, row.Number);

            row.TextKey = Unwritten;
            row.SmallWritten = Unwritten;
            row.StageWritten = Unwritten;
            row.PatternWritten = Unwritten;
            row.AlphaWritten = float.NaN;
            row.OffsetWritten = float.NaN;
            row.HeadWritten = Unwritten;
            row.NameWritten = Unwritten;
            row.NumberWritten = Unwritten;
        }

        private void Write(IHudPickupRowSink sink, Row row, int stage, float now)
        {
            int index = row.Index;
            if (!row.SinkShown)
            {
                sink.SetRowShown(index, true);
                row.SinkShown = true;
            }

            int small = row.Small ? 1 : 0;
            if (small != row.SmallWritten)
            {
                row.SmallWritten = small;
                sink.SetRowName(index, row.Small);
            }

            float offset = Offset(row, now);
            if (offset != row.OffsetWritten)
            {
                row.OffsetWritten = offset;
                sink.SetRowOffset(index, offset);
            }

            if (stage != row.StageWritten)
            {
                row.StageWritten = stage;
                sink.SetRowStage(index, stage);
            }

            int key = HudPickupRowTimeline.TextKey(row.A, row.E, now);
            if (key != row.TextKey)
            {
                row.TextKey = key;
                HudPickupRowTimeline.ApplyText(row.Head, key, row.Seed, false, _dim);
                HudPickupRowTimeline.ApplyText(row.Name, key, row.Seed + 1, false, _dim);
                HudPickupRowTimeline.ApplyText(row.Number, key, row.Seed + 2, true, _dim);
            }

            if (row.Head.Version != row.HeadWritten)
            {
                row.HeadWritten = row.Head.Version;
                sink.WriteRowText(index, HudPickupRowLine.Head, row.Head);
            }

            if (row.Name.Version != row.NameWritten)
            {
                row.NameWritten = row.Name.Version;
                sink.WriteRowText(index, HudPickupRowLine.Name, row.Name);
            }

            if (row.Number.Version != row.NumberWritten)
            {
                row.NumberWritten = row.Number.Version;
                sink.WriteRowText(index, HudPickupRowLine.Number, row.Number);
            }

            HudPickupRowTimeline.BarcodeState(row.Barcode, row.DimBarcode, row.A, row.E, now, row.Seed + 3, _dim, out int pattern, out float alpha);
            if (pattern != row.PatternWritten || alpha != row.AlphaWritten)
            {
                row.PatternWritten = pattern;
                row.AlphaWritten = alpha;
                sink.SetRowBarcode(index, pattern, alpha);
            }
        }

        private static void Hide(IHudPickupRowSink sink, Row row)
        {
            if (!row.SinkShown)
                return;
            row.SinkShown = false;
            sink.SetRowShown(row.Index, false);
        }

        private Row FreeRow()
        {
            for (int i = 0; i < _rows.Length; i++)
            {
                if (!_rows[i].Occupied)
                    return _rows[i];
            }

            return null;
        }

        private void Free(Row row)
        {
            row.Occupied = false;
            _occupied--;
        }

        // A row stays while it holds an object and its exit has not started.
        private static bool Stays(Row row, float now) => row.Occupied && now < row.E;

        // Frees every row that is gone, then gives a free object to the oldest waiting posts while fewer rows stay than
        // the lane fits. True when a row was filled.
        private bool ServeWaiting(float now)
        {
            int staying = 0;
            for (int i = 0; i < _rows.Length; i++)
            {
                Row row = _rows[i];
                if (row.Occupied && HudPickupRowTimeline.Stage(row.A, row.E, now) == HudPickupRowTimeline.Gone)
                    Free(row);
                else if (Stays(row, now))
                    staying++;
            }

            bool filled = false;
            while (_waiting.Count > 0 && staying < _capacity)
            {
                Row row = FreeRow();
                if (row == null)
                    break;
                Fill(row, _waiting[0], now, _occupied > 0 ? now + HudPickupRowTimeline.SlideSeconds : now);
                _waiting.RemoveAt(0);
                _occupied++;
                staying++;
                filled = true;
            }

            return filled;
        }

        // While more rows stay than the lane fits: the oldest staying row starts its exit now once it has revealed;
        // when it has not (and so no newer one has), the newest staying row goes back to the front of the wait, which
        // keeps the wait in post order.
        private void EnforceCapacity(float now)
        {
            while (true)
            {
                int staying = 0;
                Row oldest = null;
                Row newest = null;
                for (int i = 0; i < _rows.Length; i++)
                {
                    Row row = _rows[i];
                    if (!Stays(row, now))
                        continue;
                    staying++;
                    if (oldest == null || row.Seq < oldest.Seq)
                        oldest = row;
                    if (newest == null || row.Seq > newest.Seq)
                        newest = row;
                }

                if (staying <= _capacity)
                    return;

                if (now >= oldest.A)
                {
                    oldest.E = now;
                }
                else
                {
                    _waiting.Insert(0, newest.Item);
                    Free(newest);
                }
            }
        }

        // Every row, leaving ones included, takes the slot its age gives; a row whose slot moved slides there from where it is.
        private void Retarget(float now)
        {
            for (int i = 0; i < _rows.Length; i++)
            {
                Row row = _rows[i];
                if (!row.Occupied)
                    continue;

                int slot = 0;
                for (int k = 0; k < _rows.Length; k++)
                {
                    if (_rows[k].Occupied && _rows[k].Seq > row.Seq)
                        slot++;
                }

                float target = _bottom + slot * Pitch;
                if (target != row.To)
                {
                    row.From = Offset(row, now);
                    row.To = target;
                    row.SlideStart = now;
                }
            }
        }

        private static float Offset(Row row, float now)
        {
            float t = (now - row.SlideStart) / HudPickupRowTimeline.SlideSeconds;
            if (!(t < 1f))
                return row.To;
            return row.From + (row.To - row.From) * HudEasing.Evaluate(HudEase.OutCubic, t);
        }

        private static bool Same(float a, float b) => a == b || (float.IsNaN(a) && float.IsNaN(b));

        private sealed class Row
        {
            internal readonly int Index;
            internal readonly HudDecodeLine Head = new HudDecodeLine(24);
            internal readonly HudDecodeLine Name = new HudDecodeLine(28);
            internal readonly HudDecodeLine Number = new HudDecodeLine(8);

            internal bool Occupied;
            internal HudPickupRowItem Item;
            internal int Seq;
            internal float A;
            internal float E;
            internal int Seed;
            internal int Barcode;
            internal bool DimBarcode;
            internal bool Small;
            internal float From;
            internal float To;
            internal float SlideStart;

            // What the sink holds for this object.
            internal bool SinkShown;
            internal int TextKey;
            internal int SmallWritten;
            internal int StageWritten;
            internal int PatternWritten;
            internal float AlphaWritten;
            internal float OffsetWritten;
            internal int HeadWritten;
            internal int NameWritten;
            internal int NumberWritten;

            internal Row(int index) => Index = index;
        }
    }
}
