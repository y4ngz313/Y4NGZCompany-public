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

        public MoonAssignmentPresentation(
            string displayName,
            string shortName,
            string title,
            string briefing,
            string gameplayDescription,
            string artKey)
        {
            _displayName = displayName ?? string.Empty;
            _shortName = shortName ?? string.Empty;
            _title = title ?? string.Empty;
            _briefing = briefing ?? string.Empty;
            _gameplayDescription = gameplayDescription ?? string.Empty;
            _artKey = artKey ?? string.Empty;
        }

        /// <summary>True when there is anything at all to show.</summary>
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
    /// The terminal's field-support desk, published under
    /// <see cref="ModuleCapabilities.FieldSupport"/> by whichever assembly owns the contracts
    /// that answer it.
    ///
    /// <para>Separate capability from <see cref="IMoonAssignmentDirectory"/> because it is a
    /// separate question with a separate absence answer: a profile can have moon assignments and
    /// no defuse contract, and the terminal's support page must degrade to its own copy rather
    /// than to a blank moon list.</para>
    ///
    /// <para><b>Absent:</b> every read returns an empty string and the caller substitutes its
    /// own fallback text. Nothing here throws.</para>
    /// </summary>
    public interface IFieldSupportDesk
    {
        /// <summary>Status banner for the support page. Empty when there is nothing to say.</summary>
        string StatusText { get; }

        /// <summary>The defuse manual body.</summary>
        string ManualText { get; }

        /// <summary>Preamble explaining what the diagnostic will ask for.</summary>
        string DiagnosticInfoText { get; }

        /// <summary>
        /// Runs one wire diagnostic and returns the rendered result page.
        ///
        /// <para>The wire counts are passed as a
        /// <see cref="WireDiagnosticRequest"/> rather than as ten positional arguments: the
        /// reflected call this replaces bound ten parameters by position, where six consecutive
        /// <c>int</c>s meant six different colours and a transposition compiled, bound and ran
        /// silently.</para>
        /// </summary>
        string SubmitDiagnostic(WireDiagnosticRequest request);
    }

    /// <summary>One wire-diagnostic submission.</summary>
    public readonly struct WireDiagnosticRequest
    {
        private readonly string _familyName;
        private readonly string _displayName;
        private readonly string _wireOrderCsv;

        /// <summary>Device family the crew reported.</summary>
        public string FamilyName => _familyName ?? string.Empty;

        /// <summary>Device display name the crew reported.</summary>
        public string DisplayName => _displayName ?? string.Empty;

        /// <summary>Wire order as the crew entered it, comma-separated. Opaque to this layer.</summary>
        public string WireOrderCsv => _wireOrderCsv ?? string.Empty;

        /// <summary>Count of red wires.</summary>
        public readonly int RedCount;

        /// <summary>Count of blue wires.</summary>
        public readonly int BlueCount;

        /// <summary>Count of yellow wires.</summary>
        public readonly int YellowCount;

        /// <summary>Count of green wires.</summary>
        public readonly int GreenCount;

        /// <summary>Count of white wires.</summary>
        public readonly int WhiteCount;

        /// <summary>Count of black wires.</summary>
        public readonly int BlackCount;

        /// <summary>Total wires the crew counted, which need not equal the per-colour sum.</summary>
        public readonly int TotalWires;

        public WireDiagnosticRequest(
            string familyName,
            string displayName,
            int redCount,
            int blueCount,
            int yellowCount,
            int greenCount,
            int whiteCount,
            int blackCount,
            int totalWires,
            string wireOrderCsv)
        {
            _familyName = familyName ?? string.Empty;
            _displayName = displayName ?? string.Empty;
            RedCount = redCount;
            BlueCount = blueCount;
            YellowCount = yellowCount;
            GreenCount = greenCount;
            WhiteCount = whiteCount;
            BlackCount = blackCount;
            TotalWires = totalWires;
            _wireOrderCsv = wireOrderCsv ?? string.Empty;
        }
    }

    /// <summary>
    /// Consumer-side facade for both contracts. Every member has a defined answer with no
    /// provider registered, and a throwing provider can never reach the terminal's render path.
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

    /// <summary>Consumer-side facade for <see cref="IFieldSupportDesk"/>.</summary>
    public static class FieldSupport
    {
        /// <summary>True when a desk is registered. Diagnostics only.</summary>
        public static bool IsAvailable =>
            ModuleCapabilityRegistry.IsAvailable(ModuleCapabilities.FieldSupport);

        /// <summary>
        /// <see cref="IFieldSupportDesk.StatusText"/>, or an empty string when absent or
        /// throwing. Never null; the caller substitutes its own fallback copy.
        /// </summary>
        public static string StatusText => Read("statusText", desk => desk.StatusText);

        /// <summary>
        /// <see cref="IFieldSupportDesk.ManualText"/>, or an empty string when absent or
        /// throwing.
        /// </summary>
        public static string ManualText => Read("manualText", desk => desk.ManualText);

        /// <summary>
        /// <see cref="IFieldSupportDesk.DiagnosticInfoText"/>, or an empty string when absent or
        /// throwing.
        /// </summary>
        public static string DiagnosticInfoText =>
            Read("diagnosticInfoText", desk => desk.DiagnosticInfoText);

        /// <summary>
        /// <see cref="IFieldSupportDesk.SubmitDiagnostic"/>, or an empty string when absent or
        /// throwing.
        /// </summary>
        public static string SubmitDiagnostic(WireDiagnosticRequest request) =>
            Read("submitDiagnostic", desk => desk.SubmitDiagnostic(request));

        private static string Read(string key, Func<IFieldSupportDesk, string> read)
        {
            if (!ModuleCapabilityRegistry.TryGet(
                    ModuleCapabilities.FieldSupport, out IFieldSupportDesk desk))
            {
                return string.Empty;
            }

            try
            {
                return read(desk) ?? string.Empty;
            }
            catch (Exception ex)
            {
                ModuleDiagnostics.WarnOnce(
                    "fieldSupport." + key,
                    $"[FieldSupport] '{key}' failed: {ex.GetType().Name}: {ex.Message}");
                return string.Empty;
            }
        }
    }
}
