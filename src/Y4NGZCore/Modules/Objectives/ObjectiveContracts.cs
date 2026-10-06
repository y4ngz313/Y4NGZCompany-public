using System;
using System.Collections.Generic;

namespace Y4NGZCore.Modules.Objectives
{
    /// <summary>
    /// The stable kind IDs an <see cref="ObjectiveDescriptor"/> may carry.
    ///
    /// The producing feature has a richer internal enum; this is the neutral projection of it,
    /// and a consumer that does not recognize a kind must render the objective anyway using
    /// <see cref="ObjectiveDescriptor.Text"/>. The set is open — a feature may publish its own
    /// kind ID without a Y4NGZCore change.
    /// </summary>
    public static class ObjectiveKinds
    {
        /// <summary>Something the crew has to do. The default for an unspecified kind.</summary>
        public const string Action = "action";

        /// <summary>A running count — collect N, burn N, kill N.</summary>
        public const string Tally = "tally";

        /// <summary>A condition to hold, not an act to perform (stay undetected, keep power up).</summary>
        public const string Condition = "condition";

        /// <summary>Informational line with no completion of its own.</summary>
        public const string Note = "note";

        /// <summary>
        /// The explicit projection of a producer's "status" objective — a line that reports a
        /// running state rather than an act the crew performs.
        ///
        /// <para><b>Why this is a mapping rule and not a fifth ID.</b> The Contracted feature's
        /// own <c>MoonContractObjectiveKind</c> has exactly two values, <c>Action</c> and
        /// <c>Status</c>, and neither maps one-to-one onto the four IDs above. Leaving the
        /// projection to each adapter is how two adapters end up disagreeing about the same
        /// objective, so the rule is stated once, here, and executed by
        /// <see cref="Project"/>:</para>
        ///
        /// <list type="bullet">
        /// <item><description>a counted objective (<c>total &gt; 1</c>) is a
        /// <see cref="Tally"/> whatever its producer called it — the count is what a consumer
        /// renders;</description></item>
        /// <item><description>an uncounted <c>Status</c> is a <see cref="Condition"/> — a state
        /// to hold, not an act;</description></item>
        /// <item><description>an uncounted <c>Action</c> is an <see cref="Action"/>.</description></item>
        /// </list>
        /// </summary>
        public static string Project(bool isStatusKind, int total)
        {
            if (total > 1)
                return Tally;
            return isStatusKind ? Condition : Action;
        }
    }

    /// <summary>
    /// Stable IDs for the boolean escalation signals a consumer may ask about.
    ///
    /// <para>An escalation's <em>identity</em> and <em>title</em> come through
    /// <see cref="EscalationDescriptor"/>; a signal is a named fact about the escalation's
    /// progress that a presentation surface branches on without knowing which escalation is
    /// running. The set is open, and an unknown signal ID always reads false — which is the
    /// correct degraded answer for "has this happened yet?".</para>
    /// </summary>
    public static class EscalationSignals
    {
        /// <summary>
        /// The escalation's signature threat is now physically present in the world, as opposed
        /// to merely scheduled or building. The Congregation's Seraphim spawn is the shipped
        /// case; a presentation surface uses it to switch from a warning to an alarm.
        /// </summary>
        public const string ThreatManifested = "threat_manifested";
    }

    /// <summary>
    /// One objective line, flattened for consumption by a feature that did not create it.
    ///
    /// This is deliberately a superset of what the ship monitor row currently reads: the
    /// producing feature's own objective struct carries a kind, a key and a lethality flag that
    /// are dropped at today's boundary, which means a consumer cannot correlate the same
    /// objective across two frames or style a lethal objective differently. Carrying them here
    /// is the point of having a DTO rather than a tuple.
    /// </summary>
    public readonly struct ObjectiveDescriptor
    {
        private readonly string _key;
        private readonly string _text;
        private readonly string _kind;

        /// <summary>
        /// Stable per-objective identity within its producer, e.g. <c>"burn_waste"</c>. Empty
        /// when the producer has no key for it, in which case a consumer must fall back to
        /// <see cref="Text"/> and accept that a reworded objective reads as a new one.
        ///
        /// Never null, including on <c>default(ObjectiveDescriptor)</c> — a struct's default
        /// value skips the constructor, and a consumer must not have to null-check a DTO.
        /// </summary>
        public string Key => _key ?? string.Empty;

        /// <summary>
        /// Display text, already localized/worded by the producer. Never null; see
        /// <see cref="Key"/>.
        /// </summary>
        public string Text => _text ?? string.Empty;

        /// <summary>How much of <see cref="Total"/> is done.</summary>
        public readonly int Complete;

        /// <summary>
        /// Target count. Zero or less means the objective is a simple done/not-done, not a
        /// tally, and <see cref="IsComplete"/> treats it as satisfied.
        /// </summary>
        public readonly int Total;

        /// <summary>True once the objective can no longer be completed this round.</summary>
        public readonly bool Failed;

        /// <summary>
        /// A <see cref="ObjectiveKinds"/> ID; empty means <see cref="ObjectiveKinds.Action"/>.
        /// Never null; see <see cref="Key"/>.
        /// </summary>
        public string Kind => _kind ?? string.Empty;

        /// <summary>True when failing this objective ends the run or kills the crew.</summary>
        public readonly bool Lethal;

        public ObjectiveDescriptor(
            string key,
            string text,
            int complete,
            int total,
            bool failed = false,
            string kind = null,
            bool lethal = false)
        {
            _key = (key ?? string.Empty).Trim();
            _text = text ?? string.Empty;
            Complete = complete;
            Total = total;
            Failed = failed;
            _kind = ModuleCapabilityRegistry.Normalize(kind);
            Lethal = lethal;
        }

        /// <summary>
        /// True when the objective is satisfied. A failed objective is never complete, and a
        /// non-positive <see cref="Total"/> is complete as soon as <see cref="Complete"/> is not
        /// negative — matching the rule the ship monitor row already applies.
        /// </summary>
        public bool IsComplete => !Failed && (Total <= 0 || Complete >= Total);
    }

    /// <summary>
    /// One escalation, flattened. Today's cross-feature read is a bare title string plus an
    /// active flag; the ID is added so a consumer can tell "the same escalation is still
    /// running" from "a differently-worded title", which a string compare cannot.
    /// </summary>
    public readonly struct EscalationDescriptor
    {
        private readonly string _escalationId;
        private readonly string _title;

        /// <summary>
        /// Stable escalation ID, e.g. <c>"blacksite_retrieval"</c>. Empty on
        /// <see cref="None"/>. Never null, including on
        /// <c>default(EscalationDescriptor)</c> — a struct's default value skips the
        /// constructor, and a consumer must not have to null-check a DTO.
        /// </summary>
        public string EscalationId => _escalationId ?? string.Empty;

        /// <summary>
        /// Display title, e.g. <c>"BLACKSITE RETRIEVAL"</c>. Never null; see
        /// <see cref="EscalationId"/>.
        /// </summary>
        public string Title => _title ?? string.Empty;

        /// <summary>False on <see cref="None"/> and whenever nothing is running.</summary>
        public readonly bool IsActive;

        public EscalationDescriptor(string escalationId, string title, bool isActive)
        {
            _escalationId = ModuleCapabilityRegistry.Normalize(escalationId);
            _title = title ?? string.Empty;
            IsActive = isActive;
        }

        /// <summary>
        /// The "nothing is running" value. This is what a consumer sees when no escalation
        /// provider is registered at all, so the absent case and the idle case are the same
        /// value and need only one code path. Equal to <c>default</c>, which is what a provider
        /// returning an uninitialized struct produces.
        /// </summary>
        public static EscalationDescriptor None => default;
    }

    /// <summary>
    /// Published by whichever assembly owns objective tracking, under
    /// <see cref="ModuleCapabilities.Objectives"/>.
    ///
    /// <para><b>Absent:</b> there are no objectives. Consumers must render an empty list, not an
    /// error state and not a placeholder — a profile without the objective-owning feature is a
    /// supported install, and "no objectives" is the true answer, not a fallback. Use
    /// <see cref="ObjectiveDirectory.GetActiveObjectives"/>, which returns an empty array in
    /// that case, rather than resolving the interface by hand.</para>
    /// </summary>
    public interface IObjectiveDirectory
    {
        /// <summary>
        /// Every objective currently displayed to the crew, in presentation order. Never null;
        /// return an empty list when nothing is running. Called every presentation frame by at
        /// least one consumer, so implementations should return a cached list rather than
        /// rebuilding one per call.
        /// </summary>
        IReadOnlyList<ObjectiveDescriptor> GetActiveObjectives();

        /// <summary>
        /// A counter the provider bumps whenever the list
        /// <see cref="GetActiveObjectives"/> would return has changed in any way a consumer
        /// could see — membership, wording, counts, failure.
        ///
        /// <para><b>Why the contract carries this.</b> The ship monitor row recomputes a
        /// content hash every presentation frame to decide whether to redraw, and folding the
        /// whole objective list into that hash is a per-frame walk of every objective on the
        /// hot path. A monotonic revision collapses that to one integer read. Providers that
        /// have no cheap counter may return the full-list hash they already compute; the
        /// contract asks only that the value <em>change when the content changes</em> and stay
        /// stable when it does not.</para>
        ///
        /// <para>It is not required to be monotonic, only to differ across a change. Zero is a
        /// legal value and is what <see cref="ObjectiveDirectory.GetObjectiveRevision"/> reports
        /// with no provider registered, which is correct: with no provider the list is
        /// permanently empty and therefore permanently unchanged.</para>
        /// </summary>
        int ObjectiveRevision { get; }
    }

    /// <summary>
    /// Published by whichever assembly owns escalation tracking, under
    /// <see cref="ModuleCapabilities.Escalations"/>.
    ///
    /// <para><b>Absent:</b> no escalation is active — <see cref="EscalationDescriptor.None"/>.
    /// Consumers hide any escalation banner rather than showing an unknown state.</para>
    ///
    /// <para>An escalation's own objective lines come through
    /// <see cref="IObjectiveDirectory"/>, not from here; a producer that owns both registers
    /// both capabilities.</para>
    /// </summary>
    public interface IEscalationDirectory
    {
        /// <summary>
        /// The escalation currently running, or <see cref="EscalationDescriptor.None"/> when
        /// none is.
        /// </summary>
        EscalationDescriptor GetActiveEscalation();

        /// <summary>
        /// True when the named <see cref="EscalationSignals"/> fact holds for the escalation
        /// currently running. <b>An unrecognized signal ID must return false</b>, never throw:
        /// the ID set is open, and a consumer built against a newer Core must degrade to "it
        /// has not happened" rather than break the provider.
        /// </summary>
        bool HasSignal(string signalId);
    }

    /// <summary>
    /// The consumer-side facade for both directories. Every member has a defined answer with no
    /// provider registered, so a consumer never writes the absence check itself.
    /// </summary>
    public static class ObjectiveDirectory
    {
        private static readonly ObjectiveDescriptor[] Empty = new ObjectiveDescriptor[0];

        /// <summary>
        /// Active objectives, or an empty list when no provider is registered, the provider
        /// returned null, or the provider threw. A throwing provider is logged once per call
        /// through <see cref="ModuleDiagnostics"/> and reported as empty, because a presentation
        /// surface that stops updating is worse than one that shows nothing.
        /// </summary>
        public static IReadOnlyList<ObjectiveDescriptor> GetActiveObjectives()
        {
            if (!ModuleCapabilityRegistry.TryGet(
                    ModuleCapabilities.Objectives, out IObjectiveDirectory directory))
            {
                return Empty;
            }

            try
            {
                return directory.GetActiveObjectives() ?? (IReadOnlyList<ObjectiveDescriptor>)Empty;
            }
            catch (Exception ex)
            {
                ModuleDiagnostics.WarnOnce(
                    "objectives.getActiveObjectives",
                    $"[Objectives] Directory failed: {ex.GetType().Name}: {ex.Message}");
                return Empty;
            }
        }

        /// <summary>
        /// The running escalation, or <see cref="EscalationDescriptor.None"/> when no provider is
        /// registered or the provider threw.
        /// </summary>
        public static EscalationDescriptor GetActiveEscalation()
        {
            if (!ModuleCapabilityRegistry.TryGet(
                    ModuleCapabilities.Escalations, out IEscalationDirectory directory))
            {
                return EscalationDescriptor.None;
            }

            try
            {
                return directory.GetActiveEscalation();
            }
            catch (Exception ex)
            {
                ModuleDiagnostics.WarnOnce(
                    "escalations.getActiveEscalation",
                    $"[Escalations] Directory failed: {ex.GetType().Name}: {ex.Message}");
                return EscalationDescriptor.None;
            }
        }

        /// <summary>
        /// <see cref="IObjectiveDirectory.ObjectiveRevision"/>, or <c>0</c> when no provider is
        /// registered or the provider threw. Zero is the correct absent answer: with nothing
        /// registered the objective list is permanently empty and permanently unchanged, so a
        /// consumer caching on the revision never redraws and never goes stale.
        /// </summary>
        public static int GetObjectiveRevision()
        {
            if (!ModuleCapabilityRegistry.TryGet(
                    ModuleCapabilities.Objectives, out IObjectiveDirectory directory))
            {
                return 0;
            }

            try
            {
                return directory.ObjectiveRevision;
            }
            catch (Exception ex)
            {
                ModuleDiagnostics.WarnOnce(
                    "objectives.objectiveRevision",
                    $"[Objectives] Revision read failed: {ex.GetType().Name}: {ex.Message}");
                return 0;
            }
        }

        /// <summary>
        /// <see cref="IEscalationDirectory.HasSignal"/>, or false when no provider is
        /// registered, the signal ID is blank, or the provider threw. False everywhere means
        /// "it has not happened", which is what every consumer of a signal wants when nothing
        /// is installed to make it happen.
        /// </summary>
        public static bool HasEscalationSignal(string signalId)
        {
            string key = ModuleCapabilityRegistry.Normalize(signalId);
            if (key.Length == 0)
                return false;

            if (!ModuleCapabilityRegistry.TryGet(
                    ModuleCapabilities.Escalations, out IEscalationDirectory directory))
            {
                return false;
            }

            try
            {
                return directory.HasSignal(key);
            }
            catch (Exception ex)
            {
                ModuleDiagnostics.WarnOnce(
                    "escalations.hasSignal",
                    $"[Escalations] Signal read '{key}' failed: {ex.GetType().Name}: {ex.Message}");
                return false;
            }
        }
    }
}
