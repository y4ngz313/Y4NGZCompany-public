using System;
using System.Collections.Generic;
using System.Text;

namespace Y4NGZCompany.ShipSystems.MonitorRow
{
    /// <summary>
    /// One objective reduced to what the belt and the chime need. Unity-free
    /// for the same reason <see cref="MonitorRowCrewMember"/> is: the selection
    /// rule and the completion edge are the parts of this most likely to be got
    /// wrong quietly, and neither needs a running game to be checked.
    /// </summary>
    internal readonly struct MonitorRowObjective
    {
        internal MonitorRowObjective(string text, int complete, int total, bool failed)
        {
            Text = text ?? string.Empty;
            Complete = complete;
            Total = total;
            Failed = failed;
        }

        internal string Text { get; }
        internal int Complete { get; }
        internal int Total { get; }
        internal bool Failed { get; }

        /// <summary>
        /// Mirrors <c>MoonContractObjective.IsComplete</c> rather than inventing
        /// a second rule that could drift from it. A total of zero is a marker
        /// with nothing to count, and counts as done.
        /// </summary>
        internal bool IsComplete => !Failed && (Total <= 0 || Complete >= Total);
    }

    /// <summary>
    /// What the belt says and how many objectives are behind it. Both are pure
    /// readings of the objective list.
    /// </summary>
    internal static class MonitorRowObjectives
    {
        /// <summary>
        /// The first objective that is neither complete nor failed. A failed
        /// objective is skipped rather than shown: the belt exists to tell the
        /// crew what to do next, and there is nothing left to do about a failure.
        /// Returns -1 when there is nothing outstanding, which is what stops the
        /// belt claiming the row with an empty headline.
        /// </summary>
        internal static int SelectCurrentIndex(IList<MonitorRowObjective> objectives)
        {
            if (objectives == null)
                return -1;

            for (int i = 0; i < objectives.Count; i++)
            {
                MonitorRowObjective objective = objectives[i];
                if (objective.Failed || objective.IsComplete)
                    continue;
                if (string.IsNullOrWhiteSpace(objective.Text))
                    continue;
                return i;
            }
            return -1;
        }

        /// <summary>
        /// The belt's headline: the current objective, uppercased, or empty.
        /// </summary>
        internal static string SelectHeadline(IList<MonitorRowObjective> objectives)
        {
            int index = SelectCurrentIndex(objectives);
            if (index < 0)
                return string.Empty;
            return objectives[index].Text.Trim().ToUpperInvariant();
        }

        /// <summary>
        /// How many objectives are done. Progress inside an unfinished objective
        /// deliberately does not move this: the chime marks an objective
        /// completing, not a counter ticking up.
        /// </summary>
        internal static int CountComplete(IList<MonitorRowObjective> objectives)
        {
            if (objectives == null)
                return 0;

            int complete = 0;
            for (int i = 0; i < objectives.Count; i++)
            {
                if (objectives[i].IsComplete)
                    complete++;
            }
            return complete;
        }

        /// <summary>
        /// Identity of the objective set, independent of how far through it the
        /// crew are. Two sets with the same shape have comparable completion
        /// counts; two with different shapes do not, and comparing them anyway
        /// is how a contract change would ring as a completion.
        /// </summary>
        internal static string DescribeShape(IList<MonitorRowObjective> objectives)
        {
            if (objectives == null || objectives.Count == 0)
                return "none";

            StringBuilder builder = new StringBuilder(objectives.Count * 24);
            for (int i = 0; i < objectives.Count; i++)
            {
                if (i > 0) builder.Append('|');
                builder.Append(objectives[i].Text).Append(':').Append(objectives[i].Total);
            }
            return builder.ToString();
        }
    }

    /// <summary>
    /// What one observation of the objective list changed.
    /// </summary>
    internal readonly struct MonitorRowObjectiveChange
    {
        internal MonitorRowObjectiveChange(bool completed, bool headlineChanged, string headline)
        {
            Completed = completed;
            HeadlineChanged = headlineChanged;
            Headline = headline ?? string.Empty;
        }

        /// <summary>
        /// At least one more objective is done than at the previous observation
        /// of the same set. Two objectives completing between one observation
        /// and the next is one edge and rings once: the chime marks progress,
        /// and ringing it twice in a frame would read as a fault.
        /// </summary>
        internal bool Completed { get; }

        /// <summary>The belt is showing the wrong objective and owes a pass.</summary>
        internal bool HeadlineChanged { get; }

        internal string Headline { get; }
    }

    /// <summary>
    /// The completion edge and the belt's change trigger, primed on first
    /// observation.
    ///
    /// Priming is what stops the chime firing for work somebody else finished:
    /// a client joining mid-round, or a ship landing on a moon whose objectives
    /// are already done, sees a set it has never observed before, and a
    /// detector without a baseline would treat every already-complete objective
    /// as having just completed.
    ///
    /// The watch is per-client by construction. It reads the same replicated
    /// objective list the contract HUD draws from and holds its baseline
    /// locally, so every client crosses its own edge once rather than the host
    /// crossing one and telling everybody.
    /// </summary>
    internal sealed class MonitorRowObjectiveWatch
    {
        private string _shape;
        private int _complete;
        private string _headline = string.Empty;

        /// <summary>False until the first observation establishes a baseline.</summary>
        internal bool IsPrimed => _shape != null;

        internal string Headline => _headline;

        internal MonitorRowObjectiveChange Observe(IList<MonitorRowObjective> objectives)
        {
            string shape = MonitorRowObjectives.DescribeShape(objectives);
            string headline = MonitorRowObjectives.SelectHeadline(objectives);
            int complete = MonitorRowObjectives.CountComplete(objectives);

            bool sameSet = _shape != null && string.Equals(_shape, shape, StringComparison.Ordinal);
            bool completed = sameSet && complete > _complete;
            bool headlineChanged = _shape != null &&
                !string.Equals(_headline, headline, StringComparison.Ordinal);

            _shape = shape;
            _complete = complete;
            _headline = headline;
            return new MonitorRowObjectiveChange(completed, headlineChanged, headline);
        }

        /// <summary>
        /// Drops the baseline so the next surface primes instead of comparing
        /// across moons. Objectives belong to the moon the ship is standing on.
        /// </summary>
        internal void Reset()
        {
            _shape = null;
            _complete = 0;
            _headline = string.Empty;
        }
    }
}
