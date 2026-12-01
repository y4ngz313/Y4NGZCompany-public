using System;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>The five texts of the death screen that are not log lines.</summary>
    internal enum HudDeathText
    {
        CauseWord = 0,
        Where = 1,
        TagName = 2,
        Headline = 3,
        Sub = 4
    }

    /// <summary>
    /// What a <see cref="HudDeathSequence"/> writes to. Every call after <see cref="HudDeathSequence.Play"/> is made only when
    /// its value changed, so a screen at rest makes none but <see cref="SetCursor"/>. Engine-free.
    /// </summary>
    internal interface IHudDeathSink
    {
        /// <summary>The alpha of the whole screen: the field, the log, the figure, the tag and the band.</summary>
        void SetRootAlpha(float alpha);

        /// <summary>How many whole 12 px rows of the figure show, 0 to <see cref="HudDeathSequence.FigureRows"/>.</summary>
        void SetFigureRows(int rows);

        /// <summary>The band's open fraction, 0 to 1, of the layer's width.</summary>
        void SetBandOpen(float open);

        /// <summary>
        /// Line <paramref name="line"/> of the log shows for the first time this death: its key prints whole, its value is empty
        /// until <see cref="WriteLine"/>. The sink reads the line's kind, key and layout from the log. The prompt <c>&gt;</c> shows
        /// until line 0 begins.
        /// </summary>
        void BeginLine(int line);

        /// <summary>Hides every line of the log.</summary>
        void HideLines();

        /// <summary>The value of a begun line changed; <paramref name="value"/>'s buffer is valid until the next call into the sequence.</summary>
        void WriteLine(int line, HudDecodeLine value);

        /// <summary>The text changed; <paramref name="text"/>'s buffer is valid until the next call into the sequence.</summary>
        void WriteText(HudDeathText slot, HudDecodeLine text);

        /// <summary>The tag's barcode pattern (-1 hidden) and its alpha.</summary>
        void SetBarcode(int pattern, float alpha);

        /// <summary>
        /// The cursor sits on log row <paramref name="line"/>, the row after the last begun line (row 0, beside the prompt, before
        /// line 0 begins; <see cref="HudDeathLog.LineCount"/> once every line has begun), and blinks.
        /// </summary>
        void SetCursor(int line, bool visible);
    }

    /// <summary>
    /// The death screen's timeline. <see cref="Play"/> starts a death at t = 0; <see cref="Advance"/> then computes every element
    /// from t alone (each text decodes in <see cref="HudMotionStep"/> steps counted from that text's own start) and writes to the
    /// sink only what changed since it last wrote, so a long frame lands on the final state and replays no step. t only grows
    /// between two <see cref="Play"/> calls. Everything is created in the constructor: <see cref="Advance"/> allocates nothing.
    /// Engine-free.
    /// </summary>
    internal sealed class HudDeathSequence
    {
        /// <summary>Seconds the field fades in.</summary>
        internal const float FieldIn = 0.1f;

        // The log's own times in whole milliseconds, so a line's start is the float nearest its decimal time.
        private const int LogAtMs = 100;
        private const int LogEveryMs = 60;
        private const int LogWindowMs = 100;

        /// <summary>Seconds a log value takes to decode.</summary>
        internal const float LogWindow = LogWindowMs / 1000f;

        /// <summary>The figure prints top-down from <see cref="FigureAt"/> to <see cref="FigureEnd"/>.</summary>
        internal const float FigureAt = 0.3f;

        internal const float FigureEnd = 1.0f;

        /// <summary>The figure's rows.</summary>
        internal const int FigureRows = 52;

        internal const float CauseAt = 0.46f;
        internal const float CauseWindow = 0.25f;
        internal const float WhereAt = 0.51f;
        internal const float WhereWindow = 0.2f;

        /// <summary>The item list settles here: the caller settles the log on the first tick at or after it, before <see cref="Advance"/>.</summary>
        internal const float ItemsSettle = 0.52f;

        /// <summary>The band wipes open from <see cref="BandAt"/> to <see cref="BandEnd"/>.</summary>
        internal const float BandAt = 1.0f;

        internal const float BandEnd = 1.1f;

        /// <summary>The tag's barcode swaps from here, and rests on its own pattern after <see cref="BarcodeLockSteps"/> steps.</summary>
        internal const float TagAt = 1.0f;

        internal const int BarcodeLockSteps = 4;
        internal const float TagNameAt = 1.05f;
        internal const float TagNameWindow = 0.2f;
        internal const float HeadAt = 1.1f;
        internal const float HeadWindow = 0.5f;
        internal const float SubAt = 1.6f;
        internal const float SubWindow = 0.2f;

        /// <summary>The cursor blinks on for this many steps (0.25 s), then off for as many.</summary>
        internal const int CursorBlinkSteps = 5;

        /// <summary>The whole screen fades out from here to <see cref="FadeEnd"/>.</summary>
        internal const float FadeAt = 2.567f;

        /// <summary>From here <see cref="Advance"/> returns false: the screen is done and its root alpha is 0.</summary>
        internal const float FadeEnd = 2.817f;

        /// <summary>The latest second the presenter holds the screen's stock claim.</summary>
        internal const float ReleaseCap = 4.25f;

        /// <summary>The band's headline.</summary>
        internal const string Headline = "[CRITICAL SYSTEM FAILURE]";

        /// <summary>The text under the band.</summary>
        internal const string Sub = "LIFE SUPPORT: OFFLINE";

        private const float TagNameAlpha = 0.85f;
        private const int TextCount = 5;
        private const int BarcodeSeedKey = MaxSeedKeys - 1;
        private const int MaxSeedKeys = HudDeathLog.MaxLines + TextCount + 1;

        private static readonly float[] TextStarts = { CauseAt, WhereAt, TagNameAt, HeadAt, SubAt };
        private static readonly int[] TextLasts =
        {
            LastLock(CauseWindow), LastLock(WhereWindow), LastLock(TagNameWindow), LastLock(HeadWindow), LastLock(SubWindow)
        };

        private static readonly int LineLast = LastLock(LogWindow);

        private readonly IHudDeathSink _sink;
        private readonly float _dim;
        private readonly HudDecodeLine[] _lines = new HudDecodeLine[HudDeathLog.MaxLines];
        private readonly HudDecodeLine[] _texts = new HudDecodeLine[TextCount];
        private readonly int[] _lineApplied = new int[HudDeathLog.MaxLines];
        private readonly int[] _textApplied = new int[TextCount];
        private readonly int[] _seeds = new int[MaxSeedKeys];

        private HudDeathLog _log;
        private int _begun;
        private int _ownBarcode;
        private float _rootAlpha;
        private int _figureRows;
        private float _bandOpen;
        private int _barcodePattern;
        private float _barcodeAlpha;
        private int _cursorLine;
        private bool _cursorVisible;

        /// <summary>
        /// <paramref name="dim"/> is the dim ink alpha: the alpha of the cause block's moon and time and of a swapping barcode, and
        /// the factor of a glyph that has not locked yet.
        /// </summary>
        internal HudDeathSequence(IHudDeathSink sink, float dim)
        {
            _sink = sink ?? throw new ArgumentNullException(nameof(sink));
            _dim = dim;
            for (int i = 0; i < _lines.Length; i++)
                _lines[i] = new HudDecodeLine(HudDeathLog.LineCapacity);

            _texts[(int)HudDeathText.CauseWord] = new HudDecodeLine(HudDeathLog.CauseCap);
            _texts[(int)HudDeathText.Where] = new HudDecodeLine(HudDeathLog.WhereCapacity);
            _texts[(int)HudDeathText.TagName] = new HudDecodeLine(HudDeathLog.TagCap);
            _texts[(int)HudDeathText.Headline] = new HudDecodeLine(Headline.Length);
            _texts[(int)HudDeathText.Sub] = new HudDecodeLine(Sub.Length);
        }

        /// <summary>
        /// Starts a death on <paramref name="log"/> at t = 0, also while one plays, and resets the sink to the screen's first frame.
        /// Each text's scramble seed derives from <paramref name="seed"/>.
        /// </summary>
        internal void Play(HudDeathLog log, int seed)
        {
            _log = log ?? throw new ArgumentNullException(nameof(log));
            for (int i = 0; i < _seeds.Length; i++)
                _seeds[i] = unchecked((int)HudScramble.Hash(seed, i, 0));

            _begun = 0;
            _ownBarcode = log.BarcodeIndex;
            Array.Clear(_lineApplied, 0, _lineApplied.Length);
            _texts[(int)HudDeathText.CauseWord].Begin(log.CauseWord, 1f);
            _texts[(int)HudDeathText.Where].Begin(log.Where, _dim);
            _texts[(int)HudDeathText.TagName].Begin(log.TagName, TagNameAlpha);
            _texts[(int)HudDeathText.Headline].Begin(Headline, 1f);
            _texts[(int)HudDeathText.Sub].Begin(Sub, 1f);
            for (int i = 0; i < TextCount; i++)
                _textApplied[i] = -1;

            _rootAlpha = 0f;
            _figureRows = 0;
            _bandOpen = 0f;
            _barcodePattern = -1;
            _barcodeAlpha = 0f;
            _cursorLine = 0;
            _cursorVisible = true;

            _sink.SetRootAlpha(_rootAlpha);
            _sink.SetFigureRows(_figureRows);
            _sink.SetBandOpen(_bandOpen);
            _sink.HideLines();
            for (int i = 0; i < TextCount; i++)
                _sink.WriteText((HudDeathText)i, _texts[i]);
            _sink.SetBarcode(_barcodePattern, _barcodeAlpha);
            _sink.SetCursor(_cursorLine, _cursorVisible);
        }

        /// <summary>True when t has reached <see cref="ItemsSettle"/> and the playing log has not settled its items yet.</summary>
        internal bool SettlementDue(float t) => _log != null && !_log.Settled && t >= ItemsSettle;

        /// <summary>
        /// Writes the screen's state at <paramref name="t"/> seconds since <see cref="Play"/>; false once t has reached
        /// <see cref="FadeEnd"/> (or before any <see cref="Play"/>): the screen is done and its root alpha is 0.
        /// </summary>
        internal bool Advance(float t)
        {
            if (_log == null)
                return false;

            WriteRoot(t);
            WriteFigure(t);
            WriteBand(t);
            BeginLines(t);
            DecodeLines(t);
            DecodeTexts(t);
            WriteBarcode(t);
            WriteCursor(t);
            return t < FadeEnd;
        }

        // The start of log line i, the float nearest its decimal time.
        private static float LineStart(int line) => (LogAtMs + line * LogEveryMs) / 1000f;

        // The step a decode's last glyph locks on: the window in whole steps, at least 1.
        private static int LastLock(float window) => Math.Max(1, (int)Math.Round(window / HudMotionStep.Seconds));

        private static float Ramp(float from, float to, float t)
        {
            if (!(t > from))
                return 0f;
            if (t >= to)
                return 1f;
            return (t - from) / (to - from);
        }

        private void WriteRoot(float t)
        {
            float alpha = Ramp(0f, FieldIn, t) * (1f - Ramp(FadeAt, FadeEnd, t));
            if (alpha == _rootAlpha)
                return;
            _rootAlpha = alpha;
            _sink.SetRootAlpha(alpha);
        }

        private void WriteFigure(float t)
        {
            int rows = t < FigureAt ? 0 : Math.Min(FigureRows, (int)(FigureRows * Ramp(FigureAt, FigureEnd, t)) + 1);
            if (rows == _figureRows)
                return;
            _figureRows = rows;
            _sink.SetFigureRows(rows);
        }

        private void WriteBand(float t)
        {
            float open = HudEasing.Evaluate(HudEase.OutCubic, Ramp(BandAt, BandEnd, t));
            if (open == _bandOpen)
                return;
            _bandOpen = open;
            _sink.SetBandOpen(open);
        }

        private void BeginLines(float t)
        {
            int count = _log.LineCount;
            while (_begun < count && HudMotionStep.Index(LineStart(_begun), t) >= 0)
            {
                int line = _begun++;
                _lines[line].Begin(_log.Value(line), _log.ValueAlpha(line));
                _lineApplied[line] = -1;
                _sink.BeginLine(line);
            }
        }

        private void DecodeLines(float t)
        {
            for (int line = 0; line < _begun; line++)
            {
                if (Decode(_lines[line], ref _lineApplied[line], HudMotionStep.Index(LineStart(line), t), LineLast, _seeds[line]))
                    _sink.WriteLine(line, _lines[line]);
            }
        }

        private void DecodeTexts(float t)
        {
            for (int i = 0; i < TextCount; i++)
            {
                if (Decode(_texts[i], ref _textApplied[i], HudMotionStep.Index(TextStarts[i], t), TextLasts[i], _seeds[HudDeathLog.MaxLines + i]))
                    _sink.WriteText((HudDeathText)i, _texts[i]);
            }
        }

        // The output depends only on the step up to the last lock step, so a step already applied is skipped. -1 is a cleared line.
        private bool Decode(HudDecodeLine line, ref int applied, int step, int last, int seed)
        {
            int key = step < 0 ? -1 : Math.Min(step, last);
            if (key == applied)
                return false;
            applied = key;
            return line.Decode(key, 1, last, seed, false, _dim);
        }

        private void WriteBarcode(float t)
        {
            int step = HudMotionStep.Index(TagAt, t);
            int pattern;
            float alpha;
            if (step < 0)
            {
                pattern = -1;
                alpha = 0f;
            }
            else if (step >= BarcodeLockSteps)
            {
                pattern = _ownBarcode;
                alpha = 1f;
            }
            else
            {
                pattern = HudBarcode.SwapIndex(_ownBarcode, step, _seeds[BarcodeSeedKey]);
                alpha = _dim;
            }

            if (pattern == _barcodePattern && alpha == _barcodeAlpha)
                return;
            _barcodePattern = pattern;
            _barcodeAlpha = alpha;
            _sink.SetBarcode(pattern, alpha);
        }

        private void WriteCursor(float t)
        {
            // The log is done when its last line's value has decoded; the cursor blinks from then.
            float done = (LogAtMs + (_log.LineCount - 1) * LogEveryMs + LogWindowMs) / 1000f;
            int step = HudMotionStep.Index(done, t);
            bool visible = step < 0 || (step / CursorBlinkSteps) % 2 == 0;
            if (_begun == _cursorLine && visible == _cursorVisible)
                return;
            _cursorLine = _begun;
            _cursorVisible = visible;
            _sink.SetCursor(_begun, visible);
        }
    }
}
