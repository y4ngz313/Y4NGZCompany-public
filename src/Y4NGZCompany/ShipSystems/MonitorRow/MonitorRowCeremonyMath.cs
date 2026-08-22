using System;
using System.Collections.Generic;

namespace Y4NGZCompany.ShipSystems.MonitorRow
{
    /// <summary>
    /// One render step of the rewards typewriter. A step is what actually hits
    /// the rig camera: several characters appear together and one tick plays,
    /// which is what keeps the effect readable as typing while the render rate
    /// stays bounded no matter how fast the configured character delay is.
    /// </summary>
    internal readonly struct MonitorRowTypewriterStep
    {
        internal MonitorRowTypewriterStep(
            int lineIndex,
            int visibleChars,
            float delaySeconds,
            bool lineCompleted)
        {
            LineIndex = lineIndex;
            VisibleChars = visibleChars;
            DelaySeconds = delaySeconds;
            LineCompleted = lineCompleted;
        }

        internal int LineIndex { get; }

        /// <summary>Characters of the line visible once this step renders.</summary>
        internal int VisibleChars { get; }

        /// <summary>The wait after this step renders, before the next one.</summary>
        internal float DelaySeconds { get; }

        /// <summary>True on the step that finishes its line.</summary>
        internal bool LineCompleted { get; }
    }

    /// <summary>
    /// Pure arithmetic for the quota rewards ceremony: the typewriter schedule
    /// the big monitors follow and the texture transforms that turn a
    /// wrap-repeat tile into a marquee across a row of faces. Unity-free so the
    /// regression suite can hold the whole timing and tiling model.
    /// </summary>
    internal static class MonitorRowCeremonyMath
    {
        /// <summary>
        /// The floor between two rig renders. Each render is a manual HDRP
        /// camera pass costing multiple milliseconds, so the batching below is
        /// a hard bound rather than a preference: no configured character delay
        /// may produce more renders per second than this allows.
        /// </summary>
        internal const float MinRenderStepSeconds = 1f / 15f;

        /// <summary>
        /// A safety ceiling on total typing time. Content is never truncated to
        /// meet it; the character delay is compressed proportionally instead.
        /// </summary>
        internal const float MaxTypingSecondsDefault = 20f;

        /// <summary>
        /// The render steps that type <paramref name="lines"/> out one line at
        /// a time. Whitespace reveals free — it rides along with the batch it
        /// precedes and adds no delay, exactly as the takeover dialogue's
        /// typewriter treats it.
        /// </summary>
        internal static MonitorRowTypewriterStep[] BuildTypewriterSchedule(
            string[] lines,
            float secondsPerChar,
            float minRenderStepSeconds,
            float maxTypingSeconds)
        {
            if (lines == null || lines.Length == 0)
                return Array.Empty<MonitorRowTypewriterStep>();

            secondsPerChar = Clamp(secondsPerChar, 0.001f, 1f);
            minRenderStepSeconds = Clamp(minRenderStepSeconds, 0.01f, 1f);
            if (maxTypingSeconds <= 0f)
                maxTypingSeconds = MaxTypingSecondsDefault;

            // Compression, not truncation: when the ideal schedule would run
            // longer than the ceiling, every character gets proportionally
            // faster and every line still types in full.
            int totalTypedChars = 0;
            for (int i = 0; i < lines.Length; i++)
                totalTypedChars += CountTypedCharacters(lines[i]);
            float idealSeconds = totalTypedChars * secondsPerChar;
            float effectiveSecondsPerChar = idealSeconds > maxTypingSeconds
                ? secondsPerChar * (maxTypingSeconds / idealSeconds)
                : secondsPerChar;

            // Batching: enough characters per render step that the wait between
            // two renders never undercuts the floor.
            int charsPerStep = Math.Max(
                1,
                (int)Math.Ceiling(minRenderStepSeconds / effectiveSecondsPerChar));

            List<MonitorRowTypewriterStep> steps = new List<MonitorRowTypewriterStep>();
            for (int lineIndex = 0; lineIndex < lines.Length; lineIndex++)
            {
                string line = lines[lineIndex] ?? string.Empty;
                if (line.Length == 0)
                {
                    steps.Add(new MonitorRowTypewriterStep(lineIndex, 0, 0f, true));
                    continue;
                }

                int position = 0;
                while (position < line.Length)
                {
                    int typedInBatch = 0;
                    while (position < line.Length && typedInBatch < charsPerStep)
                    {
                        if (!char.IsWhiteSpace(line[position]))
                            typedInBatch++;
                        position++;
                    }
                    // Trailing whitespace costs nothing; sweep it into this step
                    // so no step exists only to reveal spaces.
                    while (position < line.Length && char.IsWhiteSpace(line[position]))
                        position++;

                    bool completed = position >= line.Length;
                    steps.Add(new MonitorRowTypewriterStep(
                        lineIndex,
                        position,
                        typedInBatch * effectiveSecondsPerChar,
                        completed));
                }
            }

            return steps.ToArray();
        }

        /// <summary>Total typing time of a schedule, excluding per-line pauses.</summary>
        internal static float ScheduleDuration(MonitorRowTypewriterStep[] schedule)
        {
            if (schedule == null)
                return 0f;
            float total = 0f;
            for (int i = 0; i < schedule.Length; i++)
                total += schedule[i].DelaySeconds;
            return total;
        }

        private static int CountTypedCharacters(string line)
        {
            if (string.IsNullOrEmpty(line))
                return 0;
            int count = 0;
            for (int i = 0; i < line.Length; i++)
            {
                if (!char.IsWhiteSpace(line[i]))
                    count++;
            }
            return count;
        }

        /// <summary>
        /// The world arc length one belt tile period covers on a row whose
        /// visible width is <paramref name="visibleWidthPixels"/> mapped onto
        /// <paramref name="arcSpan"/>. The ribbon's pixels and the belts' agree
        /// about size on purpose: both are read at the same distance.
        /// </summary>
        internal static float ComputeRibbonPeriodWorldLength(
            float arcSpan,
            int visibleWidthPixels,
            int tileWidthPixels)
        {
            arcSpan = Math.Max(0.001f, arcSpan);
            visibleWidthPixels = Math.Max(1, visibleWidthPixels);
            tileWidthPixels = Math.Max(1, tileWidthPixels);
            return arcSpan * tileWidthPixels / visibleWidthPixels;
        }

        /// <summary>
        /// The one shared texture-transform x-scale for the ticker row's banner
        /// binding. Row-slice overlay meshes carry UVs of arc position over
        /// <paramref name="virtualLength"/>, so this maps one tile period onto
        /// <see cref="ComputeRibbonPeriodWorldLength"/> of real wall and lets
        /// the wrap-repeat sampler continue it across the whole row.
        /// </summary>
        internal static float ComputeBannerRibbonScale(
            float virtualLength,
            float arcSpan,
            int visibleWidthPixels,
            int tileWidthPixels)
        {
            float period = ComputeRibbonPeriodWorldLength(
                arcSpan, visibleWidthPixels, tileWidthPixels);
            return Math.Max(0.001f, virtualLength) / period;
        }

        /// <summary>
        /// The texture transform for one face whose overlay UVs span 0..1
        /// across its own width. Faces fed the same period and offset show one
        /// continuous marquee: each samples exactly its arc slice of the
        /// ribbon, so the composition crosses bezels without a step.
        /// </summary>
        internal static void ComputeRibbonFaceTransform(
            float faceArcMin,
            float faceArcWidth,
            float periodWorldLength,
            float uOffset,
            out float scaleX,
            out float offsetX)
        {
            periodWorldLength = Math.Max(0.001f, periodWorldLength);
            scaleX = Math.Max(0.0001f, faceArcWidth) / periodWorldLength;
            offsetX = Repeat(faceArcMin / periodWorldLength + uOffset);
        }

        /// <summary>
        /// Advances a ribbon offset by one frame. The offset is measured in
        /// tile periods, so travel speed in strip pixels divides by the tile
        /// width. <paramref name="travelSign"/> is +1 or -1; the two ceremony
        /// ribbons pass opposite signs, which is the entire counter-scroll.
        /// </summary>
        internal static float AdvanceRibbonOffset(
            float uOffset,
            float deltaSeconds,
            float pixelsPerSecond,
            int tileWidthPixels,
            int travelSign)
        {
            tileWidthPixels = Math.Max(1, tileWidthPixels);
            float advance = deltaSeconds * Math.Abs(pixelsPerSecond) / tileWidthPixels;
            return Repeat(uOffset + (travelSign < 0 ? -advance : advance));
        }

        /// <summary>
        /// Restricts configured ribbon text to glyphs the row font can draw. A
        /// missing glyph renders as a box, and a row of boxes is a bug report
        /// rather than a ceremony. Decorative characters degrade to plain
        /// equivalents before being dropped; text that sanitizes to nothing
        /// falls back to <paramref name="fallback"/> (returned unsanitized —
        /// callers pass a known-safe default).
        /// </summary>
        internal static string SanitizeRibbonText(
            string text,
            Func<char, bool> supportsCharacter,
            string fallback)
        {
            if (supportsCharacter == null)
                return string.IsNullOrEmpty(text) ? fallback ?? string.Empty : text;

            text = text ?? string.Empty;
            char[] result = new char[text.Length];
            int length = 0;
            bool hasVisible = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (!supportsCharacter(c))
                {
                    c = Degrade(c);
                    if (c == '\0' || !supportsCharacter(c))
                        continue;
                }
                result[length++] = c;
                if (!char.IsWhiteSpace(c))
                    hasVisible = true;
            }

            if (!hasVisible)
                return fallback ?? string.Empty;
            return new string(result, 0, length).Trim();
        }

        private static char Degrade(char c)
        {
            switch (c)
            {
                case '★':
                case '☆':
                case '✦':
                case '•':
                    return '*';
                case '·':
                case '–':
                case '—':
                    return '-';
                default:
                    return '\0';
            }
        }

        private static float Clamp(float value, float min, float max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        private static float Repeat(float value)
        {
            value -= (float)Math.Floor(value);
            return value < 0f ? value + 1f : value;
        }
    }
}
