using System;
using System.Collections.Generic;
using System.Text;
using Y4NGZCompany.Bootstrap;

namespace Y4NGZCompany.ShipSystems.MonitorRow
{
    /// <summary>
    /// Optional row tracing, behind the shared "Verbose Logging" setting.
    ///
    /// The row is almost entirely visual, so a failed verification used to be
    /// unable to distinguish "the belt never claimed the row" from "the belt
    /// claimed it and drew nothing". These entries answer the first half
    /// mechanically and leave only the aesthetic judgement to a person.
    ///
    /// Two rules keep it affordable. Every entry is a transition, because the
    /// slow tick runs at roughly 3.3Hz against a 0.5ms budget and a line per
    /// tick would be both unreadable and expensive. And every caller checks
    /// <see cref="Enabled"/> before composing its description, so the cost with
    /// the setting off is one bool read.
    /// </summary>
    internal static class MonitorRowDiagnostics
    {
        private static readonly Dictionary<string, string> LastByTopic =
            new Dictionary<string, string>(StringComparer.Ordinal);

        internal static bool Enabled => TerminalUpgradesBootstrap.VerboseLogging?.Value == true;

        /// <summary>
        /// Records a value for a topic and logs only when it differs from the
        /// last one recorded for that same topic.
        /// </summary>
        internal static void Transition(string topic, string description)
        {
            if (!Enabled || string.IsNullOrEmpty(topic))
                return;

            if (LastByTopic.TryGetValue(topic, out string previous) &&
                string.Equals(previous, description, StringComparison.Ordinal))
            {
                return;
            }

            LastByTopic[topic] = description;
            TerminalUpgradesBootstrap.Log?.LogInfo($"[LGUShipSystems.MonitorRow] {topic}: {description}");
        }

        /// <summary>
        /// Dropped when the row rebuilds its runtime. Without this the first
        /// pass after a rebuild is swallowed as unchanged, which is exactly the
        /// pass worth seeing.
        /// </summary>
        internal static void Reset()
        {
            LastByTopic.Clear();
        }

    }
}
