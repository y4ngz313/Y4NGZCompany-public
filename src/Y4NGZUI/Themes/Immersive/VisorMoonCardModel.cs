using System;
using UnityEngine;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>The twelve printed pieces of the moon card, in print order; the conditions' second row follows its first.</summary>
    internal enum VisorMoonCardPiece
    {
        Landing,
        Number,
        Name,
        WeatherLabel,
        WeatherValue,
        ConditionsLabel,
        ConditionsValue,
        ConditionsValue2,
        HazardLabel,
        HazardValue,
        SecurityLabel,
        SecurityValue,
    }

    /// <summary>
    /// The frame moon card's state: the printed texts, where, how big and how bright each piece sits, and the motion from
    /// the Show cue on (the rim and wires fading in, the globe turning, the leader running, the print and its caret). All
    /// places are frame px (2560 x 1440, origin top left, y down); <c>t</c> is seconds since the Show cue.
    /// <para>
    /// <b>Lines.</b> Each piece is a straight line of upright letters (sheared): its baseline is
    /// <c>y(x) = Y484 + slope * (x - 484)</c>, and the pieces of one row share one line (the number and the name; a label
    /// and its value). The font is monospace, so n letters of a piece are
    /// <c>n * advancePerCap * cap + (n - 1) * spacing</c> wide; the renderer measures <c>advancePerCap</c> once and passes it in.
    /// </para>
    /// <para>
    /// <b>Rows.</b> LANDING, the number and the name keep their places. The info rows (WEATHER, CONDITIONS and its second row, HAZARD)
    /// flow from <see cref="FirstInfoY"/>: each printed one sits <see cref="InfoRowPitch"/> below the one before it, the conditions'
    /// second row <see cref="ContinuationPitch"/> below its first, and a row that is not printed takes no place. The security line sits
    /// <see cref="SecurityRowGap"/> below the last printed info row. A row's slope is <see cref="SlopeAt"/> its Y484, the second
    /// conditions row's the first's. The places are worked out again whenever a text changes.
    /// </para>
    /// <para>
    /// <b>Cuts.</b> No name or value passes <see cref="TextRight"/>: each text's glyph limit is the room from its x to there
    /// (<see cref="GlyphLimit"/>). A name, weather word or hazard grade over its limit keeps its start and the ellipsis; the conditions
    /// break at the last space that leaves the first row within the limit, and the rest is the second row, cut the same way.
    /// </para>
    /// <para>
    /// <b>Print.</b> One character budget is spent in piece order, spaces counted: the pieces before the security line
    /// over <see cref="PrintSeconds"/>, then the security line over <see cref="SecurityPrintSeconds"/>. Pieces with no
    /// text take none of it. Engine-free; no allocation in the per-frame members, strings only in the <c>Set</c> calls.
    /// </para>
    /// </summary>
    internal sealed class VisorMoonCardModel
    {
        internal const int PieceCount = 12;

        /// <summary>The globe's centre and outer radius, frame px (the mesh's bound of 147.725 mesh units, drawn at one frame px per unit), and how far its north pole leans toward the eye, degrees.</summary>
        internal const float GlobeX = 271.04f, GlobeY = 636.06f, GlobeRadius = 147.725f, GlobeTilt = 22f;

        /// <summary>The rim mesh's outer bound about the globe's centre, frame px, halo included (the mesh's bound of 157.491 mesh units at one frame px per unit).</summary>
        internal const float RimRadius = 157.491f;

        /// <summary>The fade of the whole card on the presenter's Hide cue.</summary>
        internal const float FadeOutSeconds = 0.25f;

        /// <summary>
        /// The box the light covers, frame px: the rim's halo reaches x 113.5 to 428.5 and y 478.6 to 793.6; the text reaches
        /// <see cref="TextRight"/> and the caret's halo <see cref="CaretRight"/> past its gap (x 1266.1); the tallest card's security
        /// line is at Y484 859.5 and the box keeps 31 px below its baseline.
        /// </summary>
        internal const float CoverLeft = 40f, CoverTop = 470f, CoverRight = 1270f, CoverBottom = 891f;

        internal const float RimSeconds = 0.35f; // the rim fades in over 0 to this, linear
        internal const float WireFadeStart = 0.2f, WireFadeEnd = 0.7f; // the wires and the landing mark fade in between these, linear
        internal const float TurnStartDegrees = -16f; // the globe's turn about its pole at t 0; it ends at 0
        internal const float TurnStart = 0.2f, TurnSeconds = 1.1f; // the turn eases out (cubic) between 0.2 and 1.3 s
        internal const float LeaderStart = 1.3f, LeaderSeconds = 0.3f; // the leader's level run grows linearly over this
        internal const float LeaderElbow = 0.3437f; // the leader's uv value at its elbow: the slanted part before it appears whole
        internal const float PrintStart = 1.5f, PrintSeconds = 2.1f; // the pieces before the security line
        internal const float SecurityPrintStart = 3.6f, SecurityPrintSeconds = 0.8f; // the security line

        /// <summary>The right limit of every name and value, frame px, 40 px short of the view's centre line (x 1280): no ink passes it.</summary>
        internal const float TextRight = 1240f;

        internal const int MinNameGlyphs = 4; // a long number never cuts the name below this

        internal const float CaretGap = 5.4f; // the print head to the caret's left edge
        internal const float CaretRight = 20.68f; // the caret mesh's outer bound, halo included, right of its origin (FBX x -20.677 of the moon-card-caret mesh, the import flipping x)
        internal const float CaretMeshHeight = 21.33f; // the caret mesh's height as authored
        internal const float CaretMaxHeight = 22f; // the caret's tallest, frame px: the values, the name and the number

        private const float LineOriginX = 484f; // the x the lines' Y484 is measured at
        private const float LandingY = 564.1f, NameRowY = 605f; // LANDING's and the number and name's Y484
        private const float FirstInfoY = 673.1f; // the first printed info row's Y484
        private const float InfoRowPitch = 50.5f; // an info row to the next printed one
        private const float ContinuationPitch = 30f; // the conditions' first row to its second
        private const float SecurityRowGap = 55.4f; // the last printed info row to the security line
        private const float NameX = 618.1f; // the name's x after a number; with none it starts at the number's x
        private const float SecurityGap = 19.5f; // the security label's measured width to its value
        private const float InkLevelStrong = 1f, InkLevelSoft = 0.6f;
        private const string StormWord = "STORMY"; // the one weather that prints in the warning colour with the bolt

        private const string LandingText = "LANDING";
        private const string WeatherLabelText = "WEATHER";
        private const string ConditionsLabelText = "CONDITIONS";
        private const string HazardLabelText = "HAZARD";
        private const string ConditionsKey = "CONDITIONS:";
        private const string ActiveEnding = ": ACTIVE";
        private const string InactiveEnding = ": INACTIVE";

        // Per piece, in enum order. The security value's x is its label's end (see X).
        private static readonly float[] PieceX = { 620.3f, 484f, NameX, 488f, 687.5f, 488f, 668f, 668f, 488f, 668f, 488f, 0f };
        private static readonly float[] PieceCap = { 13f, 64f, 26f, 13f, 22f, 13f, 22f, 22f, 13f, 22f, 13f, 22f };
        private static readonly float[] PieceSpacing = { 5.42f, 0f, 6.51f, 4.34f, 2.17f, 4.34f, 2.17f, 2.17f, 4.34f, 2.17f, 4.34f, 2.17f };
        private static readonly float[] PieceLevel = { 0.6f, 1f, 1f, 0.6f, 1f, 0.6f, 0.92f, 0.92f, 0.6f, 0.92f, 0.6f, 1f }; // the security value's is set by its state

        // The line slope as a function of Y484: linear between these points, the last segment's rate continued below the last.
        private static readonly float[] SlopeY = { 564.1f, 605f, 673.1f, 723.6f, 779f };
        private static readonly float[] SlopeValue = { 0.0272f, 0.0199f, 0.0081f, -0.0014f, -0.0173f };

        private readonly string[] _texts = new string[PieceCount];
        private readonly float[] _y484 = new float[PieceCount]; // per piece, its line's baseline y at x 484 and slope, set by Place
        private readonly float[] _slope = new float[PieceCount];
        private string _name = string.Empty; // the name, the weather, the conditions and the hazard grade before their cut
        private string _weather = string.Empty;
        private string _conditions = string.Empty;
        private string _risk = string.Empty;
        private string _ellipsis = "\u2026";
        private float _advance = ImmersiveStyle.DefaultAdvancePerCap;
        private bool _storm;
        private bool _securityActive;
        private int _first; // characters of the pieces before the security line
        private int _total; // characters of all pieces

        internal VisorMoonCardModel()
        {
            for (int i = 0; i < PieceCount; i++)
                _texts[i] = string.Empty;
            _texts[(int)VisorMoonCardPiece.Landing] = LandingText;
            Recount();
            Place();
        }

        // ----------------------------------------------------------------------------------------------------- content

        /// <summary>
        /// The stock header's name part, e.g. <c>41 Experimentation</c>: leading digits and a space are the number, the rest in
        /// capitals the name, cut to its <see cref="GlyphLimit"/> (fewer after a number of more than two digits, see
        /// <see cref="X"/>); with no number (<c>Gordion</c>, <c>Spoo-Gab</c>) the whole text is the name.
        /// </summary>
        internal bool SetHeader(string name)
        {
            string text = (name ?? string.Empty).Trim();
            int digits = 0;
            while (digits < text.Length && text[digits] >= '0' && text[digits] <= '9')
                digits++;
            bool numbered = digits > 0 && digits < text.Length && text[digits] == ' ';
            _name = (numbered ? text.Substring(digits + 1) : text).Trim().ToUpperInvariant();
            bool changed = Put(VisorMoonCardPiece.Number, numbered ? text.Substring(0, digits) : string.Empty);
            changed |= PutName();
            return changed;
        }

        /// <summary>
        /// The stock summary text (one entry a line, LF or CRLF): the conditions are the text after <c>CONDITIONS:</c> on the
        /// first line that starts with it, in capitals, on one row or broken over two (see <see cref="GlyphLimit"/>); every other
        /// line (population, fauna, a <c>WEATHER:</c> line) is skipped. With no conditions the label and both rows are not printed.
        /// </summary>
        internal bool SetSummary(string summary)
        {
            _conditions = ConditionsOf(summary);
            bool changed = Put(VisorMoonCardPiece.ConditionsLabel, _conditions.Length > 0 ? ConditionsLabelText : string.Empty);
            changed |= PutConditions();
            return changed;
        }

        /// <summary>
        /// The weather's word in capitals under the label <c>WEATHER</c>, cut to its <see cref="GlyphLimit"/> (one row).
        /// <see cref="StormWord"/> alone (judged on the whole word) prints in the warning colour with the bolt;
        /// every other word prints in ink. An empty word prints no weather line.
        /// </summary>
        internal bool SetWeather(string word)
        {
            _weather = (word ?? string.Empty).Trim().ToUpperInvariant();
            bool changed = false;
            bool storm = string.Equals(_weather, StormWord, StringComparison.Ordinal);
            if (_storm != storm)
            {
                _storm = storm;
                changed = true;
            }

            changed |= Put(VisorMoonCardPiece.WeatherLabel, _weather.Length > 0 ? WeatherLabelText : string.Empty);
            changed |= PutWeather();
            return changed;
        }

        /// <summary>
        /// The stock hazard grade (<c>B</c>, <c>S+</c>, <c>Safe</c>), trimmed and in capitals, cut to its
        /// <see cref="GlyphLimit"/> (one row), under the label <c>HAZARD</c>. It always prints in ink. An empty
        /// grade prints no hazard line: the label and the value are both not printed.
        /// </summary>
        internal bool SetRisk(string value)
        {
            _risk = (value ?? string.Empty).Trim().ToUpperInvariant();
            bool changed = Put(VisorMoonCardPiece.HazardLabel, _risk.Length > 0 ? HazardLabelText : string.Empty);
            changed |= PutRisk();
            return changed;
        }

        /// <summary>
        /// The frame font's advance per px of cap, measured once by the renderer (the value it passes to <see cref="X"/> and
        /// <see cref="Caret"/>): every glyph limit depends on it, so every text is cut again. True when a drawn text changed.
        /// </summary>
        internal bool SetAdvance(float advancePerCap)
        {
            _advance = advancePerCap;
            return Recut();
        }

        /// <summary>
        /// The ellipsis a cut name, weather, conditions or hazard text ends in, from the renderer's font (<c>"\u2026"</c> by
        /// default, <c>"..."</c> when the font lacks it); a change cuts every text again. True when a drawn text changed.
        /// </summary>
        internal bool SetEllipsis(string ellipsis)
        {
            _ellipsis = ellipsis ?? string.Empty;
            return Recut();
        }

        /// <summary>
        /// The facility security status, whole: a string ending in <c>: ACTIVE</c> or <c>: INACTIVE</c> prints its label (the
        /// part up to the colon) and the value; anything else, empty included, prints no security line.
        /// </summary>
        internal bool SetSecurity(string status)
        {
            string text = (status ?? string.Empty).Trim();
            bool active = text.EndsWith(ActiveEnding, StringComparison.OrdinalIgnoreCase);
            bool inactive = text.EndsWith(InactiveEnding, StringComparison.OrdinalIgnoreCase);
            string label = string.Empty;
            string value = string.Empty;
            if (active || inactive)
            {
                int valueLength = (active ? ActiveEnding : InactiveEnding).Length - 2;
                label = text.Substring(0, text.Length - valueLength - 1).ToUpperInvariant();
                value = text.Substring(text.Length - valueLength).ToUpperInvariant();
            }

            bool changed = Put(VisorMoonCardPiece.SecurityLabel, label);
            changed |= Put(VisorMoonCardPiece.SecurityValue, value);
            if (_securityActive != active)
            {
                _securityActive = active;
                changed = true;
            }

            return changed;
        }

        /// <summary>What a piece prints, in capitals: the name, the weather, the conditions' two rows and the hazard grade cut to their glyph limits; empty when the piece is not printed.</summary>
        internal string Text(VisorMoonCardPiece piece) => _texts[(int)piece];

        // ----------------------------------------------------------------------------------------------------- layout

        /// <summary>A piece's cap height, frame px.</summary>
        internal static float Cap(VisorMoonCardPiece piece) => PieceCap[(int)piece];

        /// <summary>The extra advance after each letter of a piece, frame px.</summary>
        internal static float Spacing(VisorMoonCardPiece piece) => PieceSpacing[(int)piece];

        /// <summary>A piece's level: the labels 0.6, the values 1 (the conditions 0.92), the security value 1 when active and 0.6 when not.</summary>
        internal float Level(VisorMoonCardPiece piece) =>
            piece == VisorMoonCardPiece.SecurityValue ? (_securityActive ? InkLevelStrong : InkLevelSoft) : PieceLevel[(int)piece];

        /// <summary>The piece is drawn in the warning colour instead of ink: the weather value in a storm, the security value when active.</summary>
        internal bool Warning(VisorMoonCardPiece piece) =>
            piece == VisorMoonCardPiece.WeatherValue ? _storm : piece == VisorMoonCardPiece.SecurityValue && _securityActive;

        /// <summary>
        /// The pen origin x of a piece's first glyph. LANDING and the name share a column that moves right by the width the
        /// number has beyond two digits (the picture's), so a third digit never runs into the name; the name starts after the
        /// number, or at the number's x when there is none; the weather value starts after the bolt in a storm, else in the
        /// conditions' column where the bolt would sit; the security value follows the label's width. That is why
        /// <paramref name="advancePerCap"/> (frame px of advance per px of cap) is passed.
        /// </summary>
        internal float X(VisorMoonCardPiece piece, float advancePerCap)
        {
            switch (piece)
            {
                case VisorMoonCardPiece.Landing:
                    return PieceX[(int)piece] + ColumnShift(advancePerCap);
                case VisorMoonCardPiece.Name:
                    return _texts[(int)VisorMoonCardPiece.Number].Length > 0 ? NameX + ColumnShift(advancePerCap) : PieceX[(int)VisorMoonCardPiece.Number];
                case VisorMoonCardPiece.WeatherValue:
                    return _storm ? PieceX[(int)piece] : PieceX[(int)VisorMoonCardPiece.ConditionsValue];
                case VisorMoonCardPiece.SecurityValue:
                    int label = (int)VisorMoonCardPiece.SecurityLabel;
                    return PieceX[label] + Width(VisorMoonCardPiece.SecurityLabel, _texts[label].Length, advancePerCap) + SecurityGap;
                default:
                    return PieceX[(int)piece];
            }
        }

        /// <summary>The baseline's frame y of a piece's line at frame x <paramref name="x"/>.</summary>
        internal float BaselineY(VisorMoonCardPiece piece, float x) =>
            _y484[(int)piece] + _slope[(int)piece] * (x - LineOriginX);

        /// <summary>A piece's line slope, frame dy/dx (y down, so positive falls to the right).</summary>
        internal float Slope(VisorMoonCardPiece piece) => _slope[(int)piece];

        /// <summary>The line slope of a row whose baseline is <paramref name="y484"/> at x 484: linear between the picture's rows, the last segment's rate continued below the last.</summary>
        internal static float SlopeAt(float y484)
        {
            int i = 1;
            while (i < SlopeY.Length - 1 && y484 > SlopeY[i])
                i++;
            return SlopeValue[i - 1] + (SlopeValue[i] - SlopeValue[i - 1]) * (y484 - SlopeY[i - 1]) / (SlopeY[i] - SlopeY[i - 1]);
        }

        /// <summary>
        /// How many glyphs of <paramref name="piece"/> fit between its x and <see cref="TextRight"/>:
        /// <c>floor((TextRight - x + spacing) / (advancePerCap * cap + spacing))</c> at the advance last set. The name keeps at least
        /// <see cref="MinNameGlyphs"/>. A text longer than this is cut.
        /// </summary>
        internal int GlyphLimit(VisorMoonCardPiece piece) => Limit(piece, 0f);

        /// <summary>
        /// The glyphs a cut text of <paramref name="piece"/> prints, the ellipsis included: <see cref="GlyphLimit"/> with the room less the
        /// ellipsis's overhang past its cell (<see cref="ImmersiveStyle.EllipsisOverhangPerCap"/>, none for the <c>"..."</c> fallback).
        /// </summary>
        internal int CutLimit(VisorMoonCardPiece piece) => Limit(piece, Overhang(piece));

        private int Limit(VisorMoonCardPiece piece, float overhang)
        {
            float spacing = PieceSpacing[(int)piece];
            int glyphs = (int)Math.Floor((TextRight - overhang - X(piece, _advance) + spacing) / (_advance * PieceCap[(int)piece] + spacing));
            return piece == VisorMoonCardPiece.Name ? Math.Max(MinNameGlyphs, glyphs) : glyphs;
        }

        private float Overhang(VisorMoonCardPiece piece) => _ellipsis.Length == 1 ? ImmersiveStyle.EllipsisOverhangPerCap * PieceCap[(int)piece] : 0f;

        // ----------------------------------------------------------------------------------------------------- motion

        /// <summary>The card's level after the presenter's Hide cue <paramref name="sinceHide"/> seconds ago: 1 at once, linear to 0 at <see cref="FadeOutSeconds"/>.</summary>
        internal static float FadeOut(float sinceHide) => 1f - Mathf.Clamp01(sinceHide / FadeOutSeconds);

        /// <summary>The rim's level: fades in evenly over <see cref="RimSeconds"/>.</summary>
        internal static float RimLevel(float t) => Mathf.Clamp01(t / RimSeconds);

        /// <summary>The wires' and the landing mark's level: fades in evenly from <see cref="WireFadeStart"/> to <see cref="WireFadeEnd"/>.</summary>
        internal static float WireLevel(float t) => Mathf.Clamp01((t - WireFadeStart) / (WireFadeEnd - WireFadeStart));

        /// <summary>The globe's turn about its pole, degrees: <see cref="TurnStartDegrees"/> until 0.2 s, easing out to 0 by 1.3 s.</summary>
        internal static float TurnDegrees(float t) => TurnStartDegrees * (1f - EaseOut((t - TurnStart) / TurnSeconds));

        /// <summary>
        /// The leader's fill for <see cref="VisorMeshGroup.SetValue"/>: 0 until <see cref="LeaderStart"/>, then at once the
        /// slanted part up to <see cref="LeaderElbow"/>, and the level run grows linearly to 1 over <see cref="LeaderSeconds"/>.
        /// </summary>
        internal static float LeaderValue(float t)
        {
            float run = Mathf.Clamp01((t - LeaderStart) / LeaderSeconds);
            return run <= 0f ? 0f : LeaderElbow + (1f - LeaderElbow) * run;
        }

        /// <summary>When the print ends and the caret goes: the end of the security print with a security line, else of the main print.</summary>
        internal float PrintEnd => _texts[(int)VisorMoonCardPiece.SecurityValue].Length > 0 ? SecurityPrintStart + SecurityPrintSeconds : SecurityPrintStart;

        /// <summary>The characters shown at <paramref name="t"/> over all pieces, in print order.</summary>
        internal int Printed(float t) =>
            Mathf.RoundToInt(_first * Mathf.Clamp01((t - PrintStart) / PrintSeconds))
            + Mathf.RoundToInt((_total - _first) * Mathf.Clamp01((t - SecurityPrintStart) / SecurityPrintSeconds));

        /// <summary>The characters of <paramref name="piece"/> shown when <paramref name="printed"/> characters are.</summary>
        internal int Shown(VisorMoonCardPiece piece, int printed)
        {
            int before = 0;
            for (int i = 0; i < (int)piece; i++)
                before += _texts[i].Length;
            return Mathf.Clamp(printed - before, 0, _texts[(int)piece].Length);
        }

        /// <summary>The weather bolt shows with the first character of the weather value, in a storm only.</summary>
        internal bool BoltShown(int printed) => _storm && Shown(VisorMoonCardPiece.WeatherValue, printed) > 0;

        /// <summary>
        /// The caret, a solid block after the print head from the first printed character until <see cref="PrintEnd"/>: its
        /// left edge <paramref name="x"/> is <see cref="CaretGap"/> past the printed prefix of the piece holding the last
        /// printed character (a completed piece keeps it while the budget is spent exactly; past the ellipsis's ink when it ends in
        /// the single-glyph ellipsis), its bottom <paramref name="y"/>
        /// on that line's baseline there, and <paramref name="heightScale"/> scales the authored caret to the piece's cap
        /// (at most <see cref="CaretMaxHeight"/>). False, with the outs zero, when no caret is drawn.
        /// </summary>
        internal bool Caret(float t, float advancePerCap, out float x, out float y, out float heightScale)
        {
            x = y = heightScale = 0f;
            int left = Printed(t);
            if (left <= 0 || t >= PrintEnd)
                return false;
            for (int i = 0; i < PieceCount; i++)
            {
                int length = _texts[i].Length;
                if (left > length)
                {
                    left -= length;
                    continue;
                }

                var piece = (VisorMoonCardPiece)i;
                x = X(piece, advancePerCap) + Width(piece, left, advancePerCap) + CaretGap;
                if (left == length && _ellipsis.Length == 1 && _texts[i][length - 1] == _ellipsis[0])
                    x += Overhang(piece);
                y = BaselineY(piece, x);
                heightScale = Mathf.Min(PieceCap[i], CaretMaxHeight) / CaretMeshHeight;
                return true;
            }

            return false;
        }

        // ----------------------------------------------------------------------------------------------------- helpers

        private static float Width(VisorMoonCardPiece piece, int count, float advancePerCap) =>
            count <= 0 ? 0f : count * advancePerCap * PieceCap[(int)piece] + (count - 1) * PieceSpacing[(int)piece];

        // How far the LANDING and name column moves right: the width the number has beyond the picture's two digits.
        private float ColumnShift(float advancePerCap)
        {
            int digits = _texts[(int)VisorMoonCardPiece.Number].Length;
            return digits > 2 ? Width(VisorMoonCardPiece.Number, digits, advancePerCap) - Width(VisorMoonCardPiece.Number, 2, advancePerCap) : 0f;
        }

        private bool PutName() => Put(VisorMoonCardPiece.Name, Cut(_name, VisorMoonCardPiece.Name));

        private bool PutWeather() => Put(VisorMoonCardPiece.WeatherValue, Cut(_weather, VisorMoonCardPiece.WeatherValue));

        private bool PutRisk() => Put(VisorMoonCardPiece.HazardValue, Cut(_risk, VisorMoonCardPiece.HazardValue));

        // Everything that depends on the advance or the ellipsis, cut again.
        private bool Recut()
        {
            bool changed = PutName();
            changed |= PutWeather();
            changed |= PutConditions();
            changed |= PutRisk();
            return changed;
        }

        // The conditions on one row when they fit the limit; else the first row ends at the last space that leaves it within the limit
        // (the space is dropped; a first word longer than the row is split at the row's end) and the rest, cut like any text, is the second row.
        private bool PutConditions()
        {
            string first = _conditions;
            string second = string.Empty;
            int limit = GlyphLimit(VisorMoonCardPiece.ConditionsValue);
            if (_conditions.Length > limit)
            {
                int space = _conditions.LastIndexOf(' ', limit);
                bool spaced = space > 0;
                first = _conditions.Substring(0, spaced ? space : limit).TrimEnd();
                second = Cut(_conditions.Substring(spaced ? space + 1 : limit).TrimStart(), VisorMoonCardPiece.ConditionsValue2);
            }

            bool changed = Put(VisorMoonCardPiece.ConditionsValue, first);
            changed |= Put(VisorMoonCardPiece.ConditionsValue2, second);
            return changed;
        }

        private static float EaseOut(float x)
        {
            float rest = 1f - Mathf.Clamp01(x);
            return 1f - rest * rest * rest;
        }

        // The text when it fits the piece's glyph limit; else its start with the ellipsis within the cut limit and no space left before it.
        private string Cut(string text, VisorMoonCardPiece piece) =>
            text.Length <= GlyphLimit(piece) ? text : text.Substring(0, Math.Max(0, CutLimit(piece) - _ellipsis.Length)).TrimEnd() + _ellipsis;

        private bool Put(VisorMoonCardPiece piece, string text)
        {
            if (string.Equals(_texts[(int)piece], text, StringComparison.Ordinal))
                return false;
            _texts[(int)piece] = text;
            Recount();
            Place();
            return true;
        }

        private void Recount()
        {
            _first = 0;
            _total = 0;
            for (int i = 0; i < PieceCount; i++)
            {
                _total += _texts[i].Length;
                if (i < (int)VisorMoonCardPiece.SecurityLabel)
                    _first += _texts[i].Length;
            }
        }

        // Every line's place from the printed rows (see the class summary); a row that is not printed is set where it would go and takes no place.
        private void Place()
        {
            Line(VisorMoonCardPiece.Landing, LandingY);
            Row(VisorMoonCardPiece.Number, VisorMoonCardPiece.Name, NameRowY);
            float next = FirstInfoY; // where the next printed info row goes
            float last = float.NaN; // the last printed info row's
            Row(VisorMoonCardPiece.WeatherLabel, VisorMoonCardPiece.WeatherValue, next);
            if (Has(VisorMoonCardPiece.WeatherLabel))
            {
                last = next;
                next += InfoRowPitch;
            }

            Row(VisorMoonCardPiece.ConditionsLabel, VisorMoonCardPiece.ConditionsValue, next);
            float second = next + ContinuationPitch;
            Line(VisorMoonCardPiece.ConditionsValue2, second, _slope[(int)VisorMoonCardPiece.ConditionsValue]);
            if (Has(VisorMoonCardPiece.ConditionsLabel))
            {
                last = next;
                next += InfoRowPitch;
                if (Has(VisorMoonCardPiece.ConditionsValue2))
                {
                    last = second;
                    next = second + InfoRowPitch;
                }
            }

            Row(VisorMoonCardPiece.HazardLabel, VisorMoonCardPiece.HazardValue, next);
            if (Has(VisorMoonCardPiece.HazardLabel))
                last = next;
            Row(VisorMoonCardPiece.SecurityLabel, VisorMoonCardPiece.SecurityValue, float.IsNaN(last) ? FirstInfoY : last + SecurityRowGap);
        }

        private bool Has(VisorMoonCardPiece piece) => _texts[(int)piece].Length > 0;

        private void Line(VisorMoonCardPiece piece, float y484) => Line(piece, y484, SlopeAt(y484));

        private void Line(VisorMoonCardPiece piece, float y484, float slope)
        {
            _y484[(int)piece] = y484;
            _slope[(int)piece] = slope;
        }

        private void Row(VisorMoonCardPiece first, VisorMoonCardPiece second, float y484)
        {
            Line(first, y484);
            Line(second, y484);
        }

        // The text after the key on the first summary line that starts with it (leading white space allowed), trimmed and in capitals.
        private static string ConditionsOf(string summary)
        {
            if (summary == null)
                return string.Empty;
            int start = 0;
            while (start < summary.Length)
            {
                int end = summary.IndexOf('\n', start);
                if (end < 0)
                    end = summary.Length;
                int from = start;
                while (from < end && char.IsWhiteSpace(summary[from]))
                    from++;
                if (end - from >= ConditionsKey.Length
                    && string.Compare(summary, from, ConditionsKey, 0, ConditionsKey.Length, StringComparison.OrdinalIgnoreCase) == 0)
                    return summary.Substring(from + ConditionsKey.Length, end - from - ConditionsKey.Length).Trim().ToUpperInvariant();
                start = end + 1;
            }

            return string.Empty;
        }
    }
}
