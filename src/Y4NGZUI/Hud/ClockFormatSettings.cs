using System;
using System.Globalization;
using BepInEx.Configuration;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    internal enum ClockFormat
    {
        TwelveHour = 0,
        TwentyFourHour = 1,
    }

    /// <summary>
    /// #1631 (SB1): owns the persisted <c>[Elements] Clock Format</c> key. The default, TwelveHour, is vanilla's text and
    /// makes no write at all. TwentyFourHour rewrites <c>HUDManager.clockNumber</c> after <c>SetClock</c> through
    /// <see cref="ClockTextRewrite"/>; every consumer of that text (the stock plate, the Clock prefab) then shows it.
    /// A third-party clock owner keeps its own text, so the format yields to it.
    /// </summary>
    internal static class ClockFormatSettings
    {
        internal const string ConfigSection = "Elements";

        internal static ConfigEntry<ClockFormat> Format { get; private set; }

        /// <summary>The saved format; TwelveHour while unbound or for a value outside the enum.</summary>
        internal static ClockFormat Current
        {
            get
            {
                ClockFormat format = Format != null ? Format.Value : ClockFormat.TwelveHour;
                return format == ClockFormat.TwentyFourHour ? ClockFormat.TwentyFourHour : ClockFormat.TwelveHour;
            }
        }

        /// <summary>The format in force now: the saved one unless another mod owns the clock (in every theme, #1882 C2).</summary>
        internal static ClockFormat Effective =>
            Current == ClockFormat.TwentyFourHour
                && HudSurfaceOwnership.ThirdPartyOwnerOf(HudSurface.Clock).Kind != HudSurfaceOwnerKind.ThirdParty
                    ? ClockFormat.TwentyFourHour
                    : ClockFormat.TwelveHour;

        internal static void BindConfig(ConfigFile config)
        {
            if (Format != null || config == null)
                return;

            Format = config.Bind(ConfigSection, "Clock Format", ClockFormat.TwelveHour,
                "TwelveHour keeps the game's clock text (7:42 AM). TwentyFourHour shows 07:42 with no AM or PM, "
                + "in every theme; it yields to a third-party clock owner.");
        }
    }

    /// <summary>
    /// #1631 (SB1): vanilla's clock text in 24-hour form. Engine-free, so the rules run off-engine.
    /// </summary>
    internal static class ClockTextFormat
    {
        /// <summary>
        /// <c>"h:mm" + ("\n" or " ") + "AM"/"PM"</c> (also vanilla's midnight <c>"12:00 \n AM"</c>, and the
        /// one-line <c>"7:42 AM"</c> the Hairline sub line uses) as <c>"HH:mm"</c>. Midnight reads 00:00.
        /// Null for text that is not a 12-hour time, such as one already in 24-hour form.
        /// </summary>
        internal static string To24Hour(string twelveHour)
        {
            if (string.IsNullOrEmpty(twelveHour))
                return null;

            string[] parts = twelveHour.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 2)
                return null;

            bool pm;
            if (string.Equals(parts[1], "PM", StringComparison.OrdinalIgnoreCase))
                pm = true;
            else if (string.Equals(parts[1], "AM", StringComparison.OrdinalIgnoreCase))
                pm = false;
            else
                return null;

            int colon = parts[0].IndexOf(':');
            if (colon <= 0
                || !int.TryParse(parts[0].Substring(0, colon), NumberStyles.None, CultureInfo.InvariantCulture, out int hour)
                || !int.TryParse(parts[0].Substring(colon + 1), NumberStyles.None, CultureInfo.InvariantCulture, out int minute)
                || hour > 12 || minute > 59)
                return null;

            int hour24 = hour % 12 + (pm ? 12 : 0);
            return hour24.ToString("00", CultureInfo.InvariantCulture) + ":"
                + minute.ToString("00", CultureInfo.InvariantCulture);
        }
    }

    /// <summary>
    /// #1631 (SB1): the decision behind the <c>SetClock</c> postfix, one instance per clock text. 24 h turns each new
    /// vanilla text into <see cref="ClockTextFormat.To24Hour"/> and remembers what it replaced; going back to 12 h
    /// puts that exact vanilla text back once, at the next call, because vanilla writes a given minute only once
    /// and would otherwise leave 24-hour text up until the minute changed. With nothing replaced, 12 h decides
    /// without reading or writing anything.
    /// </summary>
    internal sealed class ClockTextRewrite
    {
        private string _vanilla;
        private string _rewritten;

        /// <summary>True while 24-hour text this instance wrote may still be up.</summary>
        internal bool Pending => _rewritten != null;

        /// <summary>
        /// The text to write over <paramref name="current"/>, or null for no write. Only a text that differs from
        /// <paramref name="current"/> is ever returned.
        /// </summary>
        internal string Next(string current, ClockFormat format)
        {
            if (format == ClockFormat.TwentyFourHour)
            {
                if (string.Equals(current, _rewritten, StringComparison.Ordinal))
                    return null;

                string text = ClockTextFormat.To24Hour(current);
                if (text == null)
                {
                    _vanilla = _rewritten = null;
                    return null;
                }

                _vanilla = current;
                _rewritten = text;
                return text;
            }

            if (_rewritten == null)
                return null;

            string restore = string.Equals(current, _rewritten, StringComparison.Ordinal) ? _vanilla : null;
            _vanilla = _rewritten = null;
            return restore;
        }
    }
}
