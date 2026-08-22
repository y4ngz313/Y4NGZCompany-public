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

        internal static bool Enabled => ShipSystemsBootstrap.VerboseLogging?.Value == true;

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
            ShipSystemsBootstrap.Log?.LogInfo($"[LGUShipSystems.MonitorRow] {topic}: {description}");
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

        /// <summary>
        /// The cache keys a feed just composed, in rotation order. Keys carry
        /// their own values — <c>orbit-save:2:1:340:0</c> — so this doubles as a
        /// readout of what each page says.
        /// </summary>
        internal static string DescribePages(List<MonitorRowCard> pages)
        {
            if (pages == null || pages.Count == 0)
                return "0 pages";

            StringBuilder builder = new StringBuilder(pages.Count * 32);
            builder.Append(pages.Count).Append(" pages [");
            for (int i = 0; i < pages.Count; i++)
            {
                if (i > 0) builder.Append(", ");
                builder.Append(pages[i] != null ? pages[i].Key : "<null>");
            }
            return builder.Append(']').ToString();
        }

        /// <summary>
        /// Who passed the aboard filter, out of how many the roster held. The
        /// pair is the point: "2 of 4" with the two names is what separates a
        /// filter that is working from one that is empty for another reason.
        /// </summary>
        internal static string DescribeAboard(List<MonitorRowCrewMember> aboard, int rosterCount)
        {
            if (aboard == null || aboard.Count == 0)
                return "nobody aboard, of " + rosterCount + " on the roster";

            StringBuilder builder = new StringBuilder(aboard.Count * 16);
            builder.Append(aboard.Count).Append(" of ").Append(rosterCount).Append(" aboard [");
            for (int i = 0; i < aboard.Count; i++)
            {
                if (i > 0) builder.Append(", ");
                builder.Append(aboard[i].Name);
            }
            return builder.Append(']').ToString();
        }
    }
}
