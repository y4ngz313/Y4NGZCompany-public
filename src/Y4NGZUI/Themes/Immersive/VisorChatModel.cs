using System;
using UnityEngine;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// One chat row of <see cref="VisorChatModel"/>. The model owns a fixed set of these and moves them between its shown
    /// rows and its leaving row, so a row keeps its <see cref="Slot"/> (the renderer's label pair) while it shifts up the
    /// stack. Every member but <see cref="Slot"/> is written by the model alone. Engine-free.
    /// </summary>
    internal sealed class VisorChatRow
    {
        internal readonly int Slot;

        /// <summary>Counted in the model's shown rows, or the leaving row.</summary>
        internal bool Active;

        /// <summary>Moves each time the row takes a new entry or the model's measure changes: the renderer reshapes the row when it differs from its last.</summary>
        internal int Revision;

        /// <summary>The name in capitals, null for a system line.</summary>
        internal string Name;

        /// <summary><see cref="Name"/> cut to <see cref="VisorChatModel.NameGlyphs"/> glyphs.</summary>
        internal string ShownName;

        /// <summary>The row's text, whole.</summary>
        internal string Text;

        /// <summary><see cref="Text"/> as cut by <see cref="VisorChatModel.Shape"/>; the whole text until then.</summary>
        internal string Shown;

        /// <summary>Where the text starts, frame px: <see cref="VisorChatModel.TextStart"/> past the name and its gap.</summary>
        internal float TextX;

        /// <summary>Rows above the bottom slot as drawn now: its place, mid-step while it moves.</summary>
        internal float RowsUp;

        /// <summary>The level of the name and of the text (a system line's text uses <see cref="TextLevel"/>), and of the marker, as drawn now.</summary>
        internal float NameLevel, TextLevel, MarkerLevel;

        /// <summary>The slope, frame dy/dx, of the slot the row is moving to: set once when it is given that place and constant during the step, so the lean changes once a message while <see cref="RowsUp"/> moves the baseline.</summary>
        internal float Slope;

        // The model's step: where the row was and goes, and the levels it blends between.
        internal float Place, PlaceFrom;
        internal float NameFrom, NameTo, TextFrom, TextTo, MarkerFrom, MarkerTo;

        internal VisorChatRow(int slot) => Slot = slot;
    }

    /// <summary>
    /// The frame chat's state: the stock log's last four entries as rows split into a name and a text, the typed row, and
    /// where, how bright and in what motion each is drawn. All places are frame px (2560 x 1440, origin top left, y down).
    /// <para>
    /// <b>Place and size.</b> Places follow the frame parts' position map, sizes the build sheet's merged fit (the pictures'
    /// design px times 1.04: caps 13 and 14, spacing 1.56, gaps 14.6, 4.2 and 72.8). The places are the approved pictures' own,
    /// carried from their design px to frame px by <c>x_f = (x_d - 100.1) / 0.9220</c> and <c>y_f = (y_d - 12.5) / 0.9846</c>,
    /// not the game's chin line. The pictures bend the chat along the visor's lower reference line: a straight wing
    /// <c>1552.91 - 0.21 x_d</c> left of design x 940, about the eye line 720 and the line's centre value 1299.12, the chat's
    /// bottom row on design y 1150. A row <c>v</c> design px above that (<c>v = -31 * rowsUp</c>) sits at
    /// <c>k = (430 + v) / 579.12</c> of the way from the eye line to the line, and each column moves by <c>k</c> times how far
    /// the wing is from its centre value there, so the rows fan out and rise to the right (<see cref="BaselineY"/>,
    /// <see cref="Slope"/>).
    /// </para>
    /// <para>
    /// <b>Time.</b> The caller passes <c>now</c> in seconds; the model never reads a clock. A new event (an arrival, typing
    /// starting or stopping) starts its step from what is drawn at that moment, also when another event came in the same
    /// frame and no step has run since; only a log replaced by other lines sets the rows at rest. <see cref="Step"/> is
    /// the once-a-frame call;
    /// <see cref="Version"/> moves whenever a drawn value does. Engine-free; no allocation in <see cref="Step"/> or the
    /// getters, strings only when the log or the typed text changes.
    /// </para>
    /// </summary>
    internal sealed class VisorChatModel
    {
        /// <summary>The log rows shown, the stock game's history length.</summary>
        internal const int MaxRows = 4;

        /// <summary>A name's glyph limit; a longer one keeps its first <c>NameGlyphs - 1</c> and the ellipsis.</summary>
        internal const int NameGlyphs = 12;

        internal const float TextStart = -32.6f; // a name's and the typed text's left edge: design x 70
        internal const float RowPitch = 31f; // design px between two rows at the bottom slot's line
        internal const float NameCap = 13f;
        internal const float NameSpacing = 1.56f; // extra advance after each name glyph
        internal const bool NameHeavy = true;
        internal const float TextCap = 14f; // the log text's and the typed text's
        internal const float NameGap = 14.6f; // the name's measured width to its text
        internal const float CaretGap = 4.2f; // the typed text's end to the caret
        internal const float UnderlineReach = 72.8f; // the typed text's end to the underline's right end
        internal const float UnderlineAuthoredEnd = 156.55f; // the underline mesh's right end as baked
        internal const float UnderlineCut = 140.33f, UnderlineHold = -46.70f; // the baked underline's reshape along x: the ink at or past the cut moves whole, at or before the hold stays
        internal const float SpineCut = 1248.76f, SpineHold = 1347.09f; // the baked spine's reshape along y: the ink at or above the cut moves whole, at or below the hold stays
        internal const float UnderlineLean = -WingSlope * ((BottomLine - Eye + 7f) / LineSpan) / DownScale; // the typing line's slope: the baseline's, 7 design px below the bottom slot's
        internal const float RowLimit = 760f; // a row's name, gap and text, and the typed text

        internal const float StepSeconds = 0.18f; // rows move, ease-out cubic
        internal const float FadeSeconds = 0.15f; // levels blend, linear
        internal const float FreshSeconds = 4f; // a new row stays lit this long after its arrival
        internal const float DimSeconds = 0.5f; // then every level eases to the unlit look, ease-out cubic

        internal const float RestName = 0.36f, RestText = 0.30f, SpineRest = 0.30f;
        internal const float FreshName = 1f, FreshText = 0.95f, MarkerLit = 1f;
        internal const float OlderName = 0.40f, OlderText = 0.34f, SpineLit = 0.50f;
        internal const float TypingName = 0.55f, TypingText = 0.50f;
        internal const float TypingLineLit = 0.60f;

        /// <summary>The spine's bottom, frame px: 7 design px below the bottom slot's baseline.</summary>
        internal const float SpineBottomY = SpineBaseline + 7f * SpineDesignPx;

        // The design's own numbers (see the class summary): its scale down and top, the bottom slot's line, the eye line, the
        // span from the eye line to the line's centre value, and the wing's distance from that centre value in frame x.
        private const float DownScale = 0.9846f, DownOffset = 12.5f;
        private const float BottomLine = 1150f, Eye = 720f, LineSpan = 579.12f;
        private const float WingHeight = 232.769f, WingSlope = 0.19362f;

        // Along the spine one design px is 1.43955 frame px; the baseline there is the bottom slot's. The mesh was authored for
        // the sample of four log rows above a typed row, whose top row is 4 rows up.
        private const float SpineBaseline = 1337.57f, SpineDesignPx = 1.43955f, SpineAbove = 16f;
        private const float SpineStretchPitch = 44.63f, SpineAuthoredTop = 4f;

        private readonly VisorChatRow[] _pool = new VisorChatRow[MaxRows + 1];
        private readonly VisorChatRow[] _shown = new VisorChatRow[MaxRows]; // oldest first
        private readonly string[] _raw = new string[MaxRows];
        private readonly string[] _names = new string[MaxRows];
        private readonly string[] _texts = new string[MaxRows];
        private readonly VisorText _style;
        private VisorTextWidth _measure;
        private string _ellipsis = "\u2026";
        private string _log;
        private bool _typing;
        private bool _active;
        private float _t0;
        private float _levelSeconds;
        private bool _eased;
        private float _freshAt;
        private bool _dimmed;
        private VisorChatRow _fresh;
        private VisorChatRow _leaving;
        private float _spineFrom, _spineTo, _spineTopFrom, _spineTopTo;
        private string _typedSource = string.Empty;
        private int _typedCaret;
        private float _typedWidth, _caretLeft;

        internal VisorChatModel()
        {
            for (int i = 0; i < _pool.Length; i++)
                _pool[i] = new VisorChatRow(i);
            _style = new VisorText { Kind = VisorTextKind.Fixed, Cap = TextCap, Align = VisorAlign.Left, Level = 1f };
            TypedShown = string.Empty;
        }

        /// <summary>Moves each time a drawn value changes: the renderer redraws when it differs from its last.</summary>
        internal int Version { get; private set; }

        /// <summary>The log rows shown, not counting the leaving row.</summary>
        internal int Count { get; private set; }

        /// <summary>A step is running: <see cref="Step"/> still has values to move.</summary>
        internal bool Moving => _active;

        /// <summary>The player is composing: the typed row, its underline and the caret show.</summary>
        internal bool Typing => _typing;

        /// <summary>The row that carries the marker: the newest arrival, from its arrival until its dim ends (or the next arrival or a rewrite); null otherwise.</summary>
        internal VisorChatRow Fresh => _fresh;

        /// <summary>The row an arrival pushed out, rising and fading until its step ends; null otherwise.</summary>
        internal VisorChatRow Leaving => _leaving;

        /// <summary>Every row the model can show at once: the shown rows and the leaving one; the renderer keeps a label pair a slot.</summary>
        internal static int Slots => MaxRows + 1;

        /// <summary>The row in slot <paramref name="slot"/>, below <see cref="Slots"/>; drawn only while its <see cref="VisorChatRow.Active"/>.</summary>
        internal VisorChatRow Row(int slot) => _pool[slot];

        /// <summary>Shown row <paramref name="index"/>, below <see cref="Count"/>: 0 the oldest, the last on the bottom slot.</summary>
        internal VisorChatRow Shown(int index) => _shown[index];

        // ----------------------------------------------------------------------------------------------------- geometry

        /// <summary>The baseline's frame y of a row <paramref name="rowsUp"/> rows above the bottom slot (fractional and negative allowed) at frame x <paramref name="x"/>.</summary>
        internal static float BaselineY(float rowsUp, float x)
        {
            float v = -RowPitch * rowsUp;
            float k = (BottomLine - Eye + v) / LineSpan;
            return (BottomLine - DownOffset + v + k * (WingHeight - WingSlope * x)) / DownScale;
        }

        /// <summary>The baseline's slope, frame dy/dx (y down, so negative rises to the right), of a row <paramref name="rowsUp"/> rows above the bottom slot.</summary>
        internal static float Slope(float rowsUp) =>
            -WingSlope * ((BottomLine - Eye - RowPitch * rowsUp) / LineSpan) / DownScale;

        /// <summary>
        /// How many rows the chat rises so that its lowest ink (the spine's foot, <see cref="SpineBottomY"/>) clears
        /// <paramref name="limit"/>, the lowest frame y it may reach. 0 for NaN and for a limit that is not above the foot
        /// (y not less than <see cref="SpineBottomY"/>): the chat stays at home.
        /// </summary>
        internal static float LiftRows(float limit) =>
            limit < SpineBottomY ? (SpineBottomY - limit) / (RowPitch * SpineDesignPx) : 0f;

        /// <summary>The lift the chat runs to: 0 while the landing moon card shows, else <see cref="LiftRows"/> of the corner's limit.</summary>
        internal static float LiftTarget(float limit, bool moonCardShowing) => moonCardShowing ? 0f : LiftRows(limit);

        // ----------------------------------------------------------------------------------------------------- lift

        /// <summary>How many rows every placement of the chat (rows, typed row, caret, marker, spine, underline) is raised by; 0 at home.</summary>
        internal float Lift { get; private set; }

        /// <summary>The baseline's frame y at <paramref name="x"/> of a row <paramref name="rowsUp"/> rows above the bottom slot, raised by <see cref="Lift"/>.</summary>
        internal float Y(float rowsUp, float x) => BaselineY(rowsUp + Lift, x);

        /// <summary>The typed row's slope: the bottom slot's, raised by <see cref="Lift"/>.</summary>
        internal float TypedSlope => Slope(Lift);

        /// <summary>How far, frame px, the spine moves for <see cref="Lift"/> (negative is up): its y on the baseline family at its own x, one row being <see cref="RowPitch"/> design px of <see cref="SpineDesignPx"/>.</summary>
        internal float SpineLift => -Lift * RowPitch * SpineDesignPx;

        /// <summary>The spine's foot, frame y, as drawn: <see cref="SpineBottomY"/> moved by <see cref="SpineLift"/>.</summary>
        internal float SpineFootY => SpineBottomY + SpineLift;

        // The underline sits this many rows above the bottom slot (7 design px below it), which is its authored lean's row.
        private const float UnderlineRows = -7f / RowPitch;

        /// <summary>How far, frame px, the underline's placement moves down for <see cref="Lift"/> (negative is up), at frame x 0.</summary>
        internal float UnderlineLift => BaselineY(UnderlineRows + Lift, 0f) - BaselineY(UnderlineRows, 0f);

        /// <summary>The underline's lean, frame dy/dx, for <see cref="Lift"/>: <see cref="UnderlineLean"/> at home.</summary>
        internal float UnderlineLeanNow => Slope(UnderlineRows + Lift);

        /// <summary>
        /// Raises the chat to <paramref name="rows"/> rows (<see cref="LiftRows"/>, tweened by the caller). Each shown row's
        /// lean follows its place at the new height; <see cref="Version"/> moves when the lift does, not when it is the same.
        /// </summary>
        internal void SetLift(float rows)
        {
            if (rows == Lift)
                return;

            Lift = rows;
            for (int i = 0; i < _pool.Length; i++)
            {
                VisorChatRow row = _pool[i];
                if (row.Active)
                    row.Slope = Slope(row.Place + rows);
            }

            Version++;
        }

        /// <summary>
        /// Takes <paramref name="lean"/> out of a part's mesh vertices in place (mesh y is up, frame y down: frame y minus
        /// lean times x, so mesh y plus lean times x), so a group placed with that shear draws the part where it was authored
        /// and a reshape along x moves its vertices along the leaning stroke.
        /// </summary>
        internal static void Unlean(Vector3[] vertices, float lean)
        {
            for (int i = 0; i < vertices.Length; i++)
                vertices[i].y += lean * vertices[i].x;
        }

        // ----------------------------------------------------------------------------------------------------- spine

        /// <summary>The spine's top row as rows above the bottom slot, mid-step while it moves; its hook sits 16 design px above that row's baseline.</summary>
        internal float SpineTop { get; private set; }

        /// <summary>The spine's level as drawn now; 0 while no row is occupied (the log's rows and the typed row).</summary>
        internal float SpineLevel { get; private set; }

        internal bool SpineShown => SpineLevel > 0f;

        /// <summary>The spine hook's frame y; its bottom sits at <see cref="SpineBottomY"/> plus <see cref="SpineLift"/>.</summary>
        internal float SpineHookY => SpineBaseline + SpineDesignPx * (-RowPitch * (SpineTop + Lift) - SpineAbove);

        /// <summary>How far, frame px, the authored spine's hook (four log rows above a typed row) moves to sit at <see cref="SpineHookY"/>: positive moves it down.</summary>
        internal float SpineDelta => SpineStretchPitch * (SpineAuthoredTop - SpineTop);

        // ----------------------------------------------------------------------------------------------------- typed row

        /// <summary>The typed text as drawn: cut to <see cref="RowLimit"/> with the ellipsis; its baseline is the bottom slot's (raised by <see cref="Lift"/>) at <see cref="TextStart"/>.</summary>
        internal string TypedShown { get; private set; }

        /// <summary>The caret's origin x: <see cref="TextStart"/> and the typed text left of the caret, then <see cref="CaretGap"/>; its baseline is <see cref="CaretY"/>.</summary>
        internal float CaretX => TextStart + _caretLeft + CaretGap;

        /// <summary>The caret's baseline at <see cref="CaretX"/>: the bottom slot's, raised by <see cref="Lift"/>.</summary>
        internal float CaretY => BaselineY(Lift, CaretX);

        /// <summary>The underline's right end x: <see cref="TextStart"/>, the typed width and <see cref="UnderlineReach"/>.</summary>
        internal float UnderlineEnd => TextStart + _typedWidth + UnderlineReach;

        /// <summary>
        /// How far, frame px of x, the authored underline's right end (<see cref="UnderlineAuthoredEnd"/>) moves to sit at <see cref="UnderlineEnd"/>:
        /// the stretch of <see cref="UnderlineCut"/> over <see cref="UnderlineHold"/>, which needs no clamp as the shortest underline still ends 86.9 px right of the hold.
        /// </summary>
        internal float UnderlineDelta => UnderlineEnd - UnderlineAuthoredEnd;

        /// <summary>The underline's level: <see cref="TypingLineLit"/> while typing, else 0.</summary>
        internal float UnderlineLevel => _typing ? TypingLineLit : 0f;

        /// <summary>The typed text's and the caret's level: 1 while typing, else 0.</summary>
        internal float TypedLevel => _typing ? 1f : 0f;

        // ----------------------------------------------------------------------------------------------------- inputs

        /// <summary>
        /// The width of a text in the log's text style and the ellipsis a cut ends in, both from the renderer's font. Call
        /// before the first <see cref="SetLog"/> or <see cref="SetTyped"/>; a change reshapes every row.
        /// </summary>
        internal void SetMeasure(VisorTextWidth measure, string ellipsis)
        {
            _measure = measure;
            _ellipsis = ellipsis ?? string.Empty;
            for (int i = 0; i < _pool.Length; i++)
            {
                VisorChatRow row = _pool[i];
                if (!row.Active)
                    continue;
                row.ShownName = CutName(row.Name);
                row.Revision++;
            }

            _typedSource = null;
            Version++;
        }

        /// <summary>
        /// Takes the stock log (entries on <c>\n</c>, empty ones dropped, the last <see cref="MaxRows"/> kept). The log text is
        /// the only source of a new line: a log that is the shown rows plus one more, or the full four shifted up by one, is an
        /// arrival of its last entry and starts a step, also when that line repeats an earlier one (<c>a, a</c> then
        /// <c>a, a, a</c>) and when the rows were empty. A log that leaves the shown rows unchanged (a fifth identical line in
        /// a row) is not seen and plays nothing. The first log the model is given, and a log whose lines are replaced by others
        /// (not an append or a shift by one), set the rows at rest with no motion, no fresh row and no marker.
        /// </summary>
        internal void SetLog(string log, float now)
        {
            if (string.Equals(log, _log, StringComparison.Ordinal))
                return;

            bool first = _log == null;
            _log = log;
            int entries = Parse(log);
            if (entries == Count && Matches(0, entries, 0))
                return;

            int leave = Count - (entries - 1);
            if (!first && entries >= 1 && (leave == 0 || leave == 1 && Count == MaxRows) && Matches(0, entries - 1, leave))
                Arrive(entries, leave, now);
            else
                Rewrite(entries);
        }

        /// <summary>
        /// The player starts or stops composing: the rows move one row up or down and the levels blend; the typed row shows or
        /// hides at once. The step starts from what is drawn now, also when another event came in the same frame; give the
        /// typing before the log, so a line the player sends rises into the row the typed text left.
        /// </summary>
        internal void SetTyping(bool composing, float now)
        {
            if (composing == _typing)
                return;

            Rebase();
            _typing = composing;
            Retarget();
            Begin(now, FadeSeconds, false);
        }

        /// <summary>The typed text and the caret's index into it; true when either changed. Never allocates unless the text changed.</summary>
        internal bool SetTyped(string text, int caret)
        {
            text = text ?? string.Empty;
            caret = Mathf.Clamp(caret, 0, text.Length);
            bool sameText = string.Equals(text, _typedSource, StringComparison.Ordinal);
            if (sameText && caret == _typedCaret)
                return false;

            if (!sameText)
            {
                _typedSource = text;
                TypedShown = VisorTopRightModel.Cut(text, RowLimit, _style, _measure, _ellipsis);
                _typedWidth = TypedShown.Length == 0 ? 0f : _measure(TypedShown, _style);
            }

            _typedCaret = caret;
            int left = Math.Min(caret, TypedShown.Length);
            _caretLeft = left == 0 ? 0f : left >= TypedShown.Length ? _typedWidth : _measure(TypedShown.Substring(0, left), _style);
            Version++;
            return true;
        }

        /// <summary>
        /// Cuts <paramref name="row"/>'s text so that its name's measured width <paramref name="nameWidth"/> (ignored for a
        /// system line), <see cref="NameGap"/> and the text stay within <see cref="RowLimit"/>, and sets where the text starts.
        /// The renderer calls it once for each row whose <see cref="VisorChatRow.Revision"/> changed.
        /// </summary>
        internal void Shape(VisorChatRow row, float nameWidth)
        {
            float x = TextStart;
            float room = RowLimit;
            if (row.ShownName != null)
            {
                x += nameWidth + NameGap;
                room -= nameWidth + NameGap;
            }

            row.TextX = x;
            row.Shown = VisorTopRightModel.Cut(row.Text, room, _style, _measure, _ellipsis);
            Version++;
        }

        /// <summary>
        /// Moves the running step to <paramref name="now"/>; true when values moved. The once-a-frame call. It also starts the
        /// dim of the fresh row <see cref="FreshSeconds"/> after its arrival, from that instant, and reports the change.
        /// </summary>
        internal bool Step(float now)
        {
            bool dimmed = false;
            if (_fresh != null && !_dimmed && now - _freshAt >= FreshSeconds)
            {
                float start = _freshAt + FreshSeconds;
                Rebase();
                _dimmed = true;
                Retarget();
                Begin(start, DimSeconds, true);
                dimmed = true;
            }

            if (!_active)
                return dimmed;

            float elapsed = now - _t0;
            float blend = _eased ? Ease(elapsed / _levelSeconds) : Mathf.Clamp01(elapsed / _levelSeconds);
            Apply(Ease(elapsed / StepSeconds), blend);
            if (elapsed >= Math.Max(StepSeconds, _levelSeconds))
            {
                _active = false;
                ReleaseLeaving();
                if (_dimmed)
                    _fresh = null;
            }

            return true;
        }

        // ----------------------------------------------------------------------------------------------------- entries

        /// <summary>
        /// One stock log entry as its name and text. A player entry is <c>&lt;color=ANY&gt;NAME&lt;/color&gt;: &lt;color=ANY&gt;'TEXT'&lt;/color&gt;</c>,
        /// split at the first <c>&lt;/color&gt;: &lt;color=</c>; the text loses one leading <c>'</c> and the final <c>'&lt;/color&gt;</c>, any other tag
        /// goes from both and the name is upper-cased. Anything else is a system line: no name (null), the text the entry
        /// without its tags.
        /// </summary>
        internal static void Split(string entry, out string name, out string text)
        {
            const string Open = "<color=";
            const string Between = "</color>: <color=";
            const string Close = "</color>";
            name = null;
            text = VisorContractText.StripTags(entry) ?? string.Empty;
            if (string.IsNullOrEmpty(entry) || !entry.StartsWith(Open, StringComparison.Ordinal))
                return;

            int nameStart = entry.IndexOf('>') + 1;
            if (nameStart == 0)
                return;

            int split = entry.IndexOf(Between, nameStart, StringComparison.Ordinal);
            if (split < 0)
                return;

            int textStart = entry.IndexOf('>', split + Between.Length) + 1;
            if (textStart == 0)
                return;

            string body = entry.Substring(textStart);
            if (body.EndsWith("'" + Close, StringComparison.Ordinal))
                body = body.Substring(0, body.Length - Close.Length - 1);
            else if (body.EndsWith(Close, StringComparison.Ordinal))
                body = body.Substring(0, body.Length - Close.Length);
            if (body.StartsWith("'", StringComparison.Ordinal))
                body = body.Substring(1);

            string player = VisorContractText.StripTags(entry.Substring(nameStart, split - nameStart));
            name = string.IsNullOrEmpty(player) ? null : player.ToUpperInvariant();
            text = VisorContractText.StripTags(body) ?? string.Empty;
        }

        // The log's last MaxRows entries split into _names and _texts; their count.
        private int Parse(string log)
        {
            int raw = 0;
            if (!string.IsNullOrEmpty(log))
            {
                for (int start = 0; start <= log.Length;)
                {
                    int end = log.IndexOf('\n', start);
                    if (end < 0)
                        end = log.Length;
                    if (end > start)
                    {
                        if (raw == MaxRows)
                        {
                            Array.Copy(_raw, 1, _raw, 0, MaxRows - 1);
                            raw--;
                        }

                        _raw[raw++] = log.Substring(start, end - start);
                    }

                    start = end + 1;
                }
            }

            for (int i = 0; i < raw; i++)
            {
                Split(_raw[i], out _names[i], out _texts[i]);
                _raw[i] = null;
            }

            return raw;
        }

        // Whether parsed entries [from, from + length) are the shown rows from shownFrom on, by name and text.
        private bool Matches(int from, int length, int shownFrom)
        {
            for (int i = 0; i < length; i++)
            {
                VisorChatRow row = _shown[shownFrom + i];
                if (!string.Equals(row.Name, _names[from + i], StringComparison.Ordinal)
                    || !string.Equals(row.Text, _texts[from + i], StringComparison.Ordinal))
                    return false;
            }

            return true;
        }

        private string CutName(string name) =>
            name == null || name.Length <= NameGlyphs ? name : name.Substring(0, NameGlyphs - 1) + _ellipsis;

        private VisorChatRow Take(string name, string text)
        {
            VisorChatRow row = null;
            for (int i = 0; i < _pool.Length && row == null; i++)
                row = _pool[i].Active ? null : _pool[i];

            row.Active = true;
            row.Revision++;
            row.Name = name;
            row.ShownName = CutName(name);
            row.Text = text;
            row.Shown = text;
            row.TextX = TextStart;
            return row;
        }

        // ----------------------------------------------------------------------------------------------------- events

        // The newest of the entries arrives: the rows step up one row, the new one rises from a row below the bottom slot and
        // fades in, the oldest leaves upward when the history was full.
        private void Arrive(int entries, int leave, float now)
        {
            Rebase();
            VisorChatRow leaving = null;
            if (leave > 0)
            {
                ReleaseLeaving();
                leaving = _shown[0];
                Array.Copy(_shown, 1, _shown, 0, Count - 1);
                _shown[--Count] = null;
            }

            VisorChatRow row = Take(_names[entries - 1], _texts[entries - 1]);
            _shown[Count++] = row;
            _fresh = row;
            _freshAt = now;
            _dimmed = false;
            Retarget();
            row.PlaceFrom = row.Place - 1f;
            row.NameFrom = row.TextFrom = row.MarkerFrom = 0f;
            if (leaving != null)
            {
                _leaving = leaving;
                leaving.Place = leaving.PlaceFrom + 1f;
                leaving.Slope = Slope(leaving.Place + Lift);
                leaving.NameTo = leaving.TextTo = leaving.MarkerTo = 0f;
            }

            Begin(now, FadeSeconds, false);
        }

        // The log was replaced: its entries stand at rest.
        private void Rewrite(int entries)
        {
            ReleaseLeaving();
            for (int i = 0; i < Count; i++)
            {
                _shown[i].Active = false;
                _shown[i] = null;
            }

            Count = 0;
            _fresh = null;
            for (int i = 0; i < entries; i++)
                _shown[Count++] = Take(_names[i], _texts[i]);

            Retarget();
            Settle();
            Apply(1f, 1f);
        }

        // Starts a step at start from the values Rebase or Settle left; its levels blend over levelSeconds, eased or linear.
        private void Begin(float start, float levelSeconds, bool eased)
        {
            _t0 = start;
            _levelSeconds = levelSeconds;
            _eased = eased;
            _active = true;
            Apply(0f, 0f);
        }

        // Ends any running step at its end state: every blend's start is its end, the leaving row is gone. A rewrite uses it.
        private void Settle()
        {
            for (int i = 0; i < _pool.Length; i++)
            {
                VisorChatRow row = _pool[i];
                if (!row.Active)
                    continue;
                row.PlaceFrom = row.Place;
                row.NameFrom = row.NameTo;
                row.TextFrom = row.TextTo;
                row.MarkerFrom = row.MarkerTo;
            }

            _spineFrom = _spineTo;
            _spineTopFrom = _spineTopTo;
            _active = false;
            ReleaseLeaving();
        }

        // Makes every blend start where it is drawn now, so an event that lands mid-step (or in the frame of another event,
        // before any step ran) moves on from the screen's values. The leaving row keeps leaving.
        private void Rebase()
        {
            for (int i = 0; i < _pool.Length; i++)
            {
                VisorChatRow row = _pool[i];
                if (!row.Active)
                    continue;
                row.PlaceFrom = row.RowsUp;
                row.NameFrom = row.NameLevel;
                row.TextFrom = row.TextLevel;
                row.MarkerFrom = row.MarkerLevel;
            }

            _spineFrom = SpineLevel;
            _spineTopFrom = SpineTop;
        }

        private void ReleaseLeaving()
        {
            if (_leaving == null)
                return;
            _leaving.Active = false;
            _leaving = null;
        }

        // The end state of the shown rows and the spine for the current log, fresh row and typing.
        private void Retarget()
        {
            float baseRows = _typing ? 1f : 0f;
            for (int i = 0; i < Count; i++)
            {
                VisorChatRow row = _shown[i];
                row.Place = baseRows + (Count - 1 - i);
                row.Slope = Slope(row.Place + Lift);
                if (IsFresh(row))
                {
                    row.NameTo = FreshName;
                    row.TextTo = FreshText;
                    row.MarkerTo = MarkerLit;
                }
                else
                {
                    row.NameTo = _typing ? TypingName : Lit ? OlderName : RestName;
                    row.TextTo = _typing ? TypingText : Lit ? OlderText : RestText;
                    row.MarkerTo = 0f;
                }
            }

            int occupied = Count + (_typing ? 1 : 0);
            if (occupied > 0)
                _spineTopTo = occupied - 1;
            _spineTo = occupied == 0 ? 0f : _typing || Lit ? SpineLit : SpineRest;
            if (!(_spineFrom > 0f))
                _spineTopFrom = _spineTopTo;
        }

        // The one place that decides a row is lit: the newest arrival, from its arrival until the dim begins.
        private bool IsFresh(VisorChatRow row) => Lit && ReferenceEquals(row, _fresh);

        // A fresh row is lit until FreshSeconds after its arrival; the dim then retargets every level to the unlit look.
        private bool Lit => _fresh != null && !_dimmed;

        // Writes the drawn values at step s (rows' places, 0..1 eased) and blend a (levels, 0..1 linear).
        private void Apply(float s, float a)
        {
            for (int i = 0; i < _pool.Length; i++)
            {
                VisorChatRow row = _pool[i];
                if (!row.Active)
                    continue;
                row.RowsUp = row.PlaceFrom + (row.Place - row.PlaceFrom) * s;
                row.NameLevel = Mathf.Lerp(row.NameFrom, row.NameTo, a);
                row.TextLevel = Mathf.Lerp(row.TextFrom, row.TextTo, a);
                row.MarkerLevel = Mathf.Lerp(row.MarkerFrom, row.MarkerTo, a);
            }

            SpineTop = _spineTopFrom + (_spineTopTo - _spineTopFrom) * s;
            SpineLevel = Mathf.Lerp(_spineFrom, _spineTo, a);
            Version++;
        }

        private static float Ease(float x)
        {
            float rest = 1f - Mathf.Clamp01(x);
            return 1f - rest * rest * rest;
        }
    }
}
