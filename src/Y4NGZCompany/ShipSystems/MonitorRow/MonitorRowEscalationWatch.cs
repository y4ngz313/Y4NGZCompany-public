using System;

namespace Y4NGZCompany.ShipSystems.MonitorRow
{
    /// <summary>
    /// When the escalation belt owes a pass. Nothing raises an event when an
    /// escalation starts, so the edge is polled — <c>HasActiveEscalation</c> and
    /// <c>ActiveTitle</c> are already read every slow tick for the feed's state
    /// token, and a title appearing is the start.
    ///
    /// Unity-free, with the clock passed in, because the cadence is the part
    /// worth checking: a reminder that fires every tick instead of every minute
    /// would take the row over completely, and it is not the kind of mistake
    /// that shows up in a short session.
    /// </summary>
    internal sealed class MonitorRowEscalationWatch
    {
        private string _title = string.Empty;
        private float _nextAt;
        private bool _active;

        internal string Title => _title;
        internal bool IsActive => _active;

        /// <summary>
        /// True when the belt owes a pass: the escalation has just started, its
        /// title changed under it, or the reminder has come round again while it
        /// is still running.
        ///
        /// The reminder is deliberately a deadline rather than an accumulator.
        /// The caller only polls while somebody can see the wall, so a crew that
        /// spent ten minutes underground comes back to one reminder rather than
        /// to ten of them queued up behind each other.
        /// </summary>
        internal bool Observe(string title, float now, float cadenceSeconds)
        {
            title = title ?? string.Empty;
            if (title.Length == 0)
            {
                Reset();
                return false;
            }

            bool started = !_active || !string.Equals(_title, title, StringComparison.Ordinal);
            _active = true;
            _title = title;

            if (!started && now < _nextAt)
                return false;

            _nextAt = now + Math.Max(1f, cadenceSeconds);
            return true;
        }

        /// <summary>
        /// Drops the escalation, for the return to space and for the row going
        /// dark. The next start is a start again rather than a reminder.
        /// </summary>
        internal void Reset()
        {
            _title = string.Empty;
            _active = false;
            _nextAt = 0f;
        }
    }
}
