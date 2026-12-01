using System;

namespace Y4NGZCore.Modules.Objectives
{
    /// <summary>
    /// Everything the terminal shows about one moon's current objective assignment, in one
    /// value.
    ///
    /// <para><b>Why a DTO and not six getters.</b> The reflected API this replaces exposed the
    /// same six strings twice over — once keyed by level <em>index</em> and once by level
    /// <em>id</em> — as twelve separate parameterless-ish methods, each looked up and cached as
    /// its own <see cref="System.Reflection.MethodInfo"/>. Every one of those was a separate
    /// chance to bind the wrong overload, and a consumer wanting all six paid twelve reflected
    /// calls per moon per redraw. One lookup returning one struct is both the faster and the
    /// harder-to-get-wrong shape.</para>
    ///
    /// <para>Every member is non-null, including on <c>default</c>: a struct's default value
    /// skips the constructor and a consumer must not have to null-check a DTO.</para>
    /// </summary>
    public readonly struct MoonAssignmentPresentation
    {
        private readonly string _displayName;
        private readonly string _shortName;
        private readonly string _title;
        private readonly string _briefing;
        private readonly string _gameplayDescription;
        private readonly string _artKey;
        private readonly string _rewardSummary;
        private readonly string _penaltySummary;

        /// <summary>Full name, e.g. <c>"Shadow Raid"</c>.</summary>
        public string DisplayName => _displayName ?? string.Empty;

        /// <summary>Abbreviated name for a narrow column.</summary>
        public string ShortName => _shortName ?? string.Empty;

        /// <summary>Heading for the moon's detail page.</summary>
        public string Title => _title ?? string.Empty;

        /// <summary>Long-form briefing body.</summary>
        public string Briefing => _briefing ?? string.Empty;

        /// <summary>One-line description of what the crew will actually be doing.</summary>
        public string GameplayDescription => _gameplayDescription ?? string.Empty;

        /// <summary>
        /// Producer-defined key for the assignment's terminal art. Opaque: the consumer passes
        /// it to its own art lookup and never parses it.
        /// </summary>
        public string ArtKey => _artKey ?? string.Empty;

        /// <summary>
        /// One line saying what succeeding pays, rendered by the assignment's owner (#1702; the
        /// owner formats its reward plan with <c>Quota.ContractEffectText.Format(plan)</c>).
        /// Empty when the owner supplied none, and the consumer then shows no reward line: it
        /// never makes one up.
        /// </summary>
        public string RewardSummary => _rewardSummary ?? string.Empty;

        /// <summary>
        /// One line saying what failing costs, rendered by the assignment's owner. Same rules as
        /// <see cref="RewardSummary"/>.
        /// </summary>
        public string PenaltySummary => _penaltySummary ?? string.Empty;

        /// <summary>
        /// True when the owner has no assignment to show for this moon: its no-assignment entry,
        /// or a moon that never takes one. Consumers then blank the assignment name and brief.
        /// Set only by the nine-argument constructor; the six- and eight-argument constructors
        /// and <c>default</c> leave it false, which reads as a real assignment, as every owner
        /// built before the flag existed publishes it. <see cref="HasContent"/> does not read it.
        /// </summary>
        public bool NoAssignment { get; }

        /// <summary>
        /// A presentation with no reward or penalty summary. Kept as its own overload so code
        /// compiled against the six-field shape binds unchanged.
        /// </summary>
        public MoonAssignmentPresentation(
            string displayName,
            string shortName,
            string title,
            string briefing,
            string gameplayDescription,
            string artKey)
            : this(displayName, shortName, title, briefing, gameplayDescription, artKey, string.Empty, string.Empty)
        {
        }

        /// <summary>
        /// A presentation with reward and penalty summaries. Null summaries read as empty.
        /// </summary>
        public MoonAssignmentPresentation(
            string displayName,
            string shortName,
            string title,
            string briefing,
            string gameplayDescription,
            string artKey,
            string rewardSummary,
            string penaltySummary)
            : this(displayName, shortName, title, briefing, gameplayDescription, artKey, rewardSummary, penaltySummary, false)
        {
        }

        /// <summary>
        /// A presentation with reward and penalty summaries and the owner's
        /// <see cref="NoAssignment"/> verdict. Null summaries read as empty.
        /// </summary>
        public MoonAssignmentPresentation(
            string displayName,
            string shortName,
            string title,
            string briefing,
            string gameplayDescription,
            string artKey,
            string rewardSummary,
            string penaltySummary,
            bool noAssignment)
        {
            _displayName = displayName ?? string.Empty;
            _shortName = shortName ?? string.Empty;
            _title = title ?? string.Empty;
            _briefing = briefing ?? string.Empty;
            _gameplayDescription = gameplayDescription ?? string.Empty;
            _artKey = artKey ?? string.Empty;
            _rewardSummary = rewardSummary ?? string.Empty;
            _penaltySummary = penaltySummary ?? string.Empty;
            NoAssignment = noAssignment;
        }

        /// <summary>
        /// True when there is anything at all to show. The reward and penalty summaries do not
        /// count: a reward line with no name, title or briefing to attach it to is not an
        /// assignment.
        /// </summary>
        public bool HasContent => DisplayName.Length > 0 || Title.Length > 0 || Briefing.Length > 0;
    }

    /// <summary>
    /// Published by whichever assembly owns per-moon objective assignments, under
    /// <see cref="ModuleCapabilities.MoonAssignments"/>.
    ///
    /// <para><b>What this replaces.</b> The terminal used to reach the assignment table through
    /// an <c>AppDomain</c> scan for an assembly literally named <c>"Y4NGZCompany"</c>, then
    /// fifteen cached reflected methods on a type inside it. That name is the monolith's: after
    /// the split the scan finds nothing, the resolver latches its failure, and every moon in the
    /// terminal silently loses its assignment name, title, briefing and art — with no exception
    /// and no log line, because "no contract mod installed" and "the assembly got renamed" are
    /// the same observation to a name-gated scan. That is the precise failure class this contract
    /// layer exists to delete.</para>
    ///
    /// <para><b>Absent:</b> no moon has an assignment. Every lookup returns false with a default
    /// <see cref="MoonAssignmentPresentation"/>, every lock returns false, and the refresh is a
    /// no-op. Consumers fall back to the moon's vanilla presentation, which is the correct answer
    /// for a profile with no assignment owner installed.</para>
    /// </summary>
    public interface IMoonAssignmentDirectory
    {
        /// <summary>
        /// Asks the owner to re-derive its assignments. <paramref name="reason"/> is a short
        /// diagnostic string, never parsed. Must be cheap enough to call when a terminal page
        /// opens.
        /// </summary>
        void RefreshAssignments(string reason);

        /// <summary>
        /// The assignment for the moon at <paramref name="levelIndex"/> in the game's current
        /// level list. Returns false when the moon has no assignment.
        ///
        /// <para><b>Index and id are different keys and both are needed.</b> A level's index
        /// into <c>StartOfRound.levels</c> moves when a moon-adding mod inserts entries; its
        /// <c>levelID</c> does not. Callers that hold one must not have to convert to the other,
        /// which is why both lookups exist rather than one plus a conversion nobody owns.</para>
        /// </summary>
        bool TryGetByLevelIndex(int levelIndex, out MoonAssignmentPresentation presentation);

        /// <summary>
        /// The assignment for the moon whose <c>levelID</c> is <paramref name="levelId"/>. See
        /// <see cref="TryGetByLevelIndex"/> for why both keys exist.
        /// </summary>
        bool TryGetByLevelId(int levelId, out MoonAssignmentPresentation presentation);

        /// <summary>
        /// Pins the moon at <paramref name="levelIndex"/> to its current assignment so a later
        /// re-roll cannot change it. Returns whether anything was locked.
        /// </summary>
        bool LockByLevelIndex(int levelIndex, string reason);

        /// <summary>
        /// <see cref="LockByLevelIndex"/> keyed by <c>levelID</c>.
        /// </summary>
        bool LockByLevelId(int levelId, string reason);
    }

    /// <summary>
    /// Consumer-side facade for <see cref="IMoonAssignmentDirectory"/>. Every member has a
    /// defined answer with no provider registered, and a throwing provider can never reach the
    /// terminal's render path.
    /// </summary>
    public static class MoonAssignments
    {
        /// <summary>True when an assignment directory is registered. Diagnostics only.</summary>
        public static bool IsAvailable =>
            ModuleCapabilityRegistry.IsAvailable(ModuleCapabilities.MoonAssignments);

        /// <summary>
        /// <see cref="IMoonAssignmentDirectory.RefreshAssignments"/>. A no-op when absent or
        /// throwing.
        /// </summary>
        public static void RefreshAssignments(string reason)
        {
            if (!ModuleCapabilityRegistry.TryGet(
                    ModuleCapabilities.MoonAssignments, out IMoonAssignmentDirectory directory))
            {
                return;
            }

            try
            {
                directory.RefreshAssignments(reason ?? string.Empty);
            }
            catch (Exception ex)
            {
                ModuleDiagnostics.WarnOnce(
                    "assignments.refresh",
                    $"[Assignments] Refresh failed: {ex.GetType().Name}: {ex.Message}");
            }
        }

        /// <summary>
        /// <see cref="IMoonAssignmentDirectory.TryGetByLevelIndex"/>, or false with a default
        /// presentation when absent or throwing.
        /// </summary>
        public static bool TryGetByLevelIndex(int levelIndex, out MoonAssignmentPresentation presentation) =>
            TryGet("byLevelIndex", levelIndex, true, out presentation);

        /// <summary>
        /// <see cref="IMoonAssignmentDirectory.TryGetByLevelId"/>, or false with a default
        /// presentation when absent or throwing.
        /// </summary>
        public static bool TryGetByLevelId(int levelId, out MoonAssignmentPresentation presentation) =>
            TryGet("byLevelId", levelId, false, out presentation);

        private static bool TryGet(
            string key, int value, bool byIndex, out MoonAssignmentPresentation presentation)
        {
            presentation = default;
            if (!ModuleCapabilityRegistry.TryGet(
                    ModuleCapabilities.MoonAssignments, out IMoonAssignmentDirectory directory))
            {
                return false;
            }

            try
            {
                return byIndex
                    ? directory.TryGetByLevelIndex(value, out presentation)
                    : directory.TryGetByLevelId(value, out presentation);
            }
            catch (Exception ex)
            {
                ModuleDiagnostics.WarnOnce(
                    "assignments." + key,
                    $"[Assignments] Lookup '{key}' failed: {ex.GetType().Name}: {ex.Message}");
                presentation = default;
                return false;
            }
        }

        /// <summary>
        /// <see cref="IMoonAssignmentDirectory.LockByLevelIndex"/>, or false when absent or
        /// throwing.
        /// </summary>
        public static bool LockByLevelIndex(int levelIndex, string reason) =>
            Lock("lockByLevelIndex", levelIndex, reason, true);

        /// <summary>
        /// <see cref="IMoonAssignmentDirectory.LockByLevelId"/>, or false when absent or
        /// throwing.
        /// </summary>
        public static bool LockByLevelId(int levelId, string reason) =>
            Lock("lockByLevelId", levelId, reason, false);

        private static bool Lock(string key, int value, string reason, bool byIndex)
        {
            if (!ModuleCapabilityRegistry.TryGet(
                    ModuleCapabilities.MoonAssignments, out IMoonAssignmentDirectory directory))
            {
                return false;
            }

            try
            {
                return byIndex
                    ? directory.LockByLevelIndex(value, reason ?? string.Empty)
                    : directory.LockByLevelId(value, reason ?? string.Empty);
            }
            catch (Exception ex)
            {
                ModuleDiagnostics.WarnOnce(
                    "assignments." + key,
                    $"[Assignments] Lock '{key}' failed: {ex.GetType().Name}: {ex.Message}");
                return false;
            }
        }
    }
}
