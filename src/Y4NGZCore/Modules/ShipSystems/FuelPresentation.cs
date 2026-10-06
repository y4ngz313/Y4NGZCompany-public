using System;
using System.Globalization;

namespace Y4NGZCore.Modules.ShipSystems
{
    /// <summary>Fuel quantities are units, never percentages. No pricing or save conversion.</summary>
    public static class FuelPresentation
    {
        public static string Amount(float value) => float.IsNaN(value) || float.IsInfinity(value)
            ? "--" : Math.Max(0f, value).ToString("0.###", CultureInfo.InvariantCulture);

        public static string Tank(float amount, float capacity) => Amount(amount) + " / " + Amount(capacity);

        public static string Gauge(float amount, float capacity)
        {
            if (float.IsNaN(amount) || float.IsInfinity(amount) || float.IsNaN(capacity) || float.IsInfinity(capacity))
                return "[..........]";
            int filled = capacity > 0f ? (int)Math.Floor(Math.Max(0f, Math.Min(1f, amount / capacity)) * 10f) : 0;
            return "[" + new string('|', filled) + new string('.', 10 - filled) + "]";
        }
    }
}
