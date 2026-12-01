using System;

namespace Y4NGZUI
{
    /// <summary>A snapshot of vanilla's clock and departure-icon state, with no second time writer.</summary>
    internal readonly struct ClockFrame
    {
        internal bool Visible { get; }
        internal float Progress { get; }
        internal bool Warning { get; }
        internal bool Leaving { get; }

        internal ClockFrame(bool visible, float progress, bool warning, bool leaving)
        {
            Visible = visible;
            Progress = progress;
            Warning = warning;
            Leaving = leaving;
        }
    }

    internal static class ClockViewModel
    {
        // Vanilla SetClock adds six hours to normalized daylight. The scheduled bar runs
        // 7:40 AM through midnight; the departure icon is a separate, non-timer signal.
        private const float BarStartMinutes = 100f;
        private const float BarLengthMinutes = 980f;
        private const float WarningMinutes = 960f;

        internal static ClockFrame Sample(float normalizedTimeOfDay, float numberOfHours,
            bool clockVisible, bool leavingIconVisible, bool ownsClock)
        {
            if (!ownsClock || !clockVisible || numberOfHours <= 0f
                || float.IsNaN(normalizedTimeOfDay) || float.IsNaN(numberOfHours)
                || float.IsInfinity(normalizedTimeOfDay) || float.IsInfinity(numberOfHours))
                return default;

            float minutes = normalizedTimeOfDay * (60f * numberOfHours);
            float progress = Math.Max(0f, Math.Min(1f, (minutes - BarStartMinutes) / BarLengthMinutes));
            return new ClockFrame(true, progress, minutes >= WarningMinutes, leavingIconVisible);
        }
    }
}
