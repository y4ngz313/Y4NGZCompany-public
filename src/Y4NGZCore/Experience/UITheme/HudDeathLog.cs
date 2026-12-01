using System;
using System.Globalization;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>What one line of the death screen's suit log is.</summary>
    internal enum HudDeathLineKind
    {
        /// <summary>The <c>&gt; SUIT LOG</c> line: a key printed whole, no value.</summary>
        Header = 0,

        /// <summary>A 1 px rule: no text.</summary>
        Rule = 1,

        /// <summary>A key printed whole and a value that decodes in the value column.</summary>
        Field = 2,

        /// <summary>A lost item: no key, a value that decodes in the value column.</summary>
        Item = 3,

        /// <summary>The closing line: no key, a value that decodes at the key column and is never cut.</summary>
        Closing = 4
    }

    /// <summary>
    /// One item the player lost at death, as plain values: its name, its scrap value (0 to 9999, and only a scrap that is
    /// not a body carries it) and whether it is a body with the dead player's name. Built by <see cref="From"/>. Engine-free.
    /// </summary>
    internal readonly struct HudDeathItem
    {
        internal const int MaxValue = 9999;

        private HudDeathItem(string name, int value, bool isScrap, bool isBody, string bodyName)
        {
            Name = name;
            Value = value;
            IsScrap = isScrap;
            IsBody = isBody;
            BodyName = bodyName;
        }

        /// <summary>The item's own name; null or blank reads <c>ITEM</c>.</summary>
        internal string Name { get; }

        /// <summary>The scrap value clamped to 0 to <see cref="MaxValue"/>; the row and the total read this number.</summary>
        internal int Value { get; }

        internal bool IsScrap { get; }

        internal bool IsBody { get; }

        /// <summary>The player the body belonged to; blank reads <c>BODY</c> alone.</summary>
        internal string BodyName { get; }

        /// <summary>True when the row prints <see cref="Value"/> and the total adds it: a scrap that is not a body.</summary>
        internal bool HasValue => IsScrap && !IsBody;

        internal static HudDeathItem From(string itemName, bool isScrap, int scrapValue, bool isBody, string bodyPlayerName) =>
            new HudDeathItem(itemName, Math.Max(0, Math.Min(MaxValue, scrapValue)), isScrap, isBody, bodyPlayerName);
    }

    /// <summary>
    /// The text of the death screen: the suit log's lines, the cause word, the moon and time, and the tag's name, built from plain
    /// values. <see cref="Begin"/> makes lines 0 to 7 (up to <c>ITEMS LOST</c>); <see cref="SettleItems"/> adds the item rows and
    /// everything after them, once per death. Strings are allocated only by those two calls. One instance is reused across deaths.
    /// Line indices run 0 to <see cref="LineCount"/> - 1. Engine-free.
    /// </summary>
    internal sealed class HudDeathLog
    {
        /// <summary>The item rows a log holds; with more lost items the last row reads <c>[+N MORE]</c>.</summary>
        internal const int MaxItemRows = 4;

        /// <summary>The lines that are not item rows.</summary>
        internal const int FixedLines = 12;

        /// <summary>The most lines a log holds.</summary>
        internal const int MaxLines = FixedLines + MaxItemRows;

        /// <summary>A value holds this many glyphs; a longer one is cut to the first glyphs and an ellipsis.</summary>
        internal const int ValueCap = 32;

        /// <summary>The cause word, brackets included.</summary>
        internal const int CauseCap = 22;

        /// <summary>The moon in <see cref="Where"/>.</summary>
        internal const int MoonCap = 28;

        /// <summary>The tag name, brackets included.</summary>
        internal const int TagCap = 24;

        /// <summary>The alpha of an item row's value.</summary>
        internal const float ItemAlpha = 0.85f;

        /// <summary>The closing line, printed at the key column and never cut.</summary>
        internal const string ClosingText = "  THE COMPANY THANKS YOU FOR YOUR SERVICE.";

        /// <summary>The most glyphs one line's value holds.</summary>
        internal static readonly int LineCapacity = Math.Max(ValueCap, ClosingText.Length);

        /// <summary>The most glyphs <see cref="Where"/> holds.</summary>
        internal static readonly int WhereCapacity = MoonCap + WhereSeparator.Length + ValueCap;

        private const string Unknown = "UNKNOWN";
        private const string NoClock = "--:--";
        private const string NoItems = "NONE";
        private const string WhereSeparator = " \u00B7 ";
        private const string Ellipsis = "\u2026";
        private const string BodyName = "BODY";
        private const string BodyPrefix = "BODY: ";
        private const string ItemName = "ITEM";
        private const string NoNumber = "#----";

        // "  " + a key + " " + dots up to 17 glyphs of key and dots: every key is 20 glyphs.
        private const string HeaderKey = "> SUIT LOG";
        private const string EmployeeKey = "  EMPLOYEE .........";
        private const string DaysKey = "  DAYS ON THE JOB ..";
        private const string MoonKey = "  MOON .............";
        private const string TimeKey = "  TIME OF DAY ......";
        private const string CauseKey = "  CAUSE OF DEATH ...";
        private const string ItemsKey = "  ITEMS LOST .......";
        private const string VitalsKey = "  VITALS ...........";
        private const string TelemetryKey = "  SUIT TELEMETRY ...";
        private const string VitalsValue = "0 HP \u00B7 NO PULSE";
        private const string TelemetryValue = "LOST";

        private const int ItemsLine = 7;
        private const int BegunLines = ItemsLine + 1;

        // The suffix every item row keeps whole: "  #0048".
        private const int NumberLength = 7;
        private const int ItemNameCap = ValueCap - NumberLength;

        private readonly HudDeathLineKind[] _kind = new HudDeathLineKind[MaxLines];
        private readonly string[] _key = new string[MaxLines];
        private readonly string[] _value = new string[MaxLines];
        private readonly float[] _alpha = new float[MaxLines];
        private readonly bool[] _danger = new bool[MaxLines];
        private readonly bool[] _atKeyColumn = new bool[MaxLines];

        // Nothing to settle until a death has begun.
        private bool _settled = true;

        /// <summary>How many lines exist now: 8 after <see cref="Begin"/>, 12 plus the item rows after <see cref="SettleItems"/>.</summary>
        internal int LineCount { get; private set; }

        /// <summary>True from <see cref="SettleItems"/> until the next <see cref="Begin"/>, and before the first.</summary>
        internal bool Settled => _settled;

        /// <summary>The cause word in brackets, as the cause block shows it.</summary>
        internal string CauseWord { get; private set; } = string.Empty;

        /// <summary>The moon (cut to <see cref="MoonCap"/> glyphs), a separator and the clock, as the cause block shows it.</summary>
        internal string Where { get; private set; } = string.Empty;

        /// <summary>The player's name in brackets, as the tag shows it.</summary>
        internal string TagName { get; private set; } = string.Empty;

        /// <summary>The barcode pattern the player's name wears.</summary>
        internal int BarcodeIndex { get; private set; }

        internal HudDeathLineKind Kind(int line) => _kind[line];

        /// <summary>The key printed whole at the key column, or empty.</summary>
        internal string Key(int line) => _key[line];

        /// <summary>The text that decodes, or empty.</summary>
        internal string Value(int line) => _value[line];

        internal float ValueAlpha(int line) => _alpha[line];

        /// <summary>True when the value is drawn in the Danger colour.</summary>
        internal bool IsDanger(int line) => _danger[line];

        /// <summary>True when the value starts at the key column instead of the value column.</summary>
        internal bool ValueAtKeyColumn(int line) => _atKeyColumn[line];

        /// <summary>
        /// Starts a new death: lines 0 to 7 from <paramref name="playerName"/>, <paramref name="daysSpent"/>,
        /// <paramref name="planetName"/>, <paramref name="clock"/> and the cause. <paramref name="causeName"/> is the defined enum
        /// name of <paramref name="cause"/>, or null when the value is undefined or modded. The <c>ITEMS LOST</c> value stays empty
        /// until <see cref="SettleItems"/>.
        /// </summary>
        internal void Begin(string playerName, int daysSpent, string planetName, string clock, int cause, string causeName)
        {
            string name = Missing(playerName) ? Unknown : playerName.ToUpperInvariant();
            string moon = Missing(planetName) ? Unknown : planetName.ToUpperInvariant().Replace(' ', '-');
            string time = Cut(Missing(clock) ? NoClock : clock, ValueCap);

            CauseWord = string.IsNullOrEmpty(causeName)
                ? "[CAUSE " + cause.ToString(CultureInfo.InvariantCulture) + "]"
                : Bracket(causeName.ToUpperInvariant(), CauseCap);
            Where = Cut(moon, MoonCap) + WhereSeparator + time;
            TagName = Bracket(name, TagCap);
            BarcodeIndex = HudBarcode.IndexFor(name);

            Set(0, HudDeathLineKind.Header, HeaderKey, string.Empty, 1f, false, false);
            Set(1, HudDeathLineKind.Rule, string.Empty, string.Empty, 1f, false, false);
            Set(2, HudDeathLineKind.Field, EmployeeKey, Cut(name, ValueCap), 1f, false, false);
            Set(3, HudDeathLineKind.Field, DaysKey, Math.Max(0, daysSpent).ToString(CultureInfo.InvariantCulture), 1f, false, false);
            Set(4, HudDeathLineKind.Field, MoonKey, Cut(moon, ValueCap), 1f, false, false);
            Set(5, HudDeathLineKind.Field, TimeKey, time, 1f, false, false);
            Set(6, HudDeathLineKind.Field, CauseKey, CauseWord, 1f, true, false);
            Set(ItemsLine, HudDeathLineKind.Field, ItemsKey, string.Empty, 1f, false, false);
            LineCount = BegunLines;
            _settled = false;
        }

        /// <summary>
        /// Settles the lost items, once per death: the <c>ITEMS LOST</c> value (<c>N · $X</c>, or <c>NONE</c>), up to
        /// <see cref="MaxItemRows"/> item rows (with more lost items the last row reads <c>[+N MORE]</c>) and the lines after them.
        /// The first <paramref name="count"/> entries of <paramref name="lost"/> are the lost items only; the caller filters out
        /// kept ones. A second call for the same death does nothing.
        /// </summary>
        internal void SettleItems(HudDeathItem[] lost, int count)
        {
            if (_settled)
                return;

            count = lost == null ? 0 : Math.Max(0, Math.Min(count, lost.Length));
            int total = 0;
            for (int i = 0; i < count; i++)
            {
                if (lost[i].HasValue)
                    total += lost[i].Value;
            }

            _value[ItemsLine] = count == 0
                ? NoItems
                : count.ToString(CultureInfo.InvariantCulture) + " \u00B7 $" + total.ToString(CultureInfo.InvariantCulture);

            int rows = Math.Min(count, MaxItemRows);
            int line = BegunLines;
            for (int row = 0; row < rows; row++)
            {
                bool more = count > MaxItemRows && row == MaxItemRows - 1;
                string text = more ? "[+" + (count - (MaxItemRows - 1)).ToString(CultureInfo.InvariantCulture) + " MORE]" : ItemRow(lost[row]);
                Set(line++, HudDeathLineKind.Item, string.Empty, text, ItemAlpha, false, false);
            }

            Set(line++, HudDeathLineKind.Field, VitalsKey, VitalsValue, 1f, false, false);
            Set(line++, HudDeathLineKind.Field, TelemetryKey, TelemetryValue, 1f, false, false);
            Set(line++, HudDeathLineKind.Rule, string.Empty, string.Empty, 1f, false, false);
            Set(line++, HudDeathLineKind.Closing, string.Empty, ClosingText, 1f, false, true);
            LineCount = line;
            _settled = true;
        }

        /// <summary>
        /// Vanilla's clock text on one line, as <c>HUDManager.GetClockTimeFormatted(normalizedTime, numberOfHours, false)</c>
        /// returns it (<c>2:01 PM</c>; vanilla's own <c>12:00   AM</c> from midnight on), without that method's writes to
        /// the HUD's fields.
        /// </summary>
        internal static string FormatClock(float normalizedTime, float numberOfHours)
        {
            int minutes = (int)(normalizedTime * (60f * numberOfHours)) + 360;
            int hours = minutes / 60;
            if (hours >= 24)
                return "12:00   AM";

            string half = hours < 12 ? " AM" : " PM";
            if (hours > 12)
                hours %= 12;
            string clock = hours.ToString("00", CultureInfo.InvariantCulture) + ":"
                + (minutes % 60).ToString("00", CultureInfo.InvariantCulture);
            return clock.TrimStart('0') + half;
        }

        private void Set(int line, HudDeathLineKind kind, string key, string value, float alpha, bool danger, bool atKeyColumn)
        {
            _kind[line] = kind;
            _key[line] = key;
            _value[line] = value;
            _alpha[line] = alpha;
            _danger[line] = danger;
            _atKeyColumn[line] = atKeyColumn;
        }

        private static string ItemRow(in HudDeathItem item)
        {
            string inner;
            if (item.IsBody)
                inner = Missing(item.BodyName) ? BodyName : (BodyPrefix + item.BodyName).ToUpperInvariant();
            else
                inner = Missing(item.Name) ? ItemName : item.Name.ToUpperInvariant();

            string number = item.HasValue ? "#" + item.Value.ToString("0000", CultureInfo.InvariantCulture) : NoNumber;
            return Bracket(inner, ItemNameCap) + "  " + number;
        }

        private static bool Missing(string text) => string.IsNullOrWhiteSpace(text);

        // "[" + inner + "]" of at most cap glyphs: a longer inner is cut inside its brackets.
        private static string Bracket(string inner, int cap) => "[" + Cut(inner, cap - 2) + "]";

        // At most cap glyphs: the first cap - 1 and an ellipsis, a surrogate pair never split.
        private static string Cut(string text, int cap)
        {
            if (text.Length <= cap)
                return text;

            int keep = cap - 1;
            if (char.IsHighSurrogate(text[keep - 1]))
                keep--;
            return text.Substring(0, keep) + Ellipsis;
        }
    }
}
