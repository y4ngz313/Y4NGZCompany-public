using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Y4NGZCore.Modules.Net
{
    /// <summary>
    /// One Y4NGZ plugin's identity on the wire: which module it is, which protocol revision it
    /// speaks, and which build it is.
    ///
    /// <para><b>Protocol revision is the only field with teeth.</b> <see cref="Version"/> is
    /// diagnostic text — two builds with different versions that speak the same revision are
    /// compatible and must stay joinable, or every patch release would split the player base.
    /// <see cref="ProtocolRevision"/> is bumped only when a wire format, a named-message payload
    /// or a host-authoritative rule changes in a way an older peer would misread.</para>
    /// </summary>
    public readonly struct ModuleManifestEntry
    {
        private readonly string _moduleId;
        private readonly string _version;

        /// <summary>
        /// Stable module identity, trimmed and lower-cased. Opaque here on purpose — this layer
        /// must name no feature — so callers pass a <c>Y4NGZCore.Lifecycle.ModuleIds</c> constant.
        /// </summary>
        public string ModuleId => _moduleId ?? string.Empty;

        /// <summary>
        /// The wire-protocol revision this build speaks. Peers with the same
        /// <see cref="ModuleId"/> and different revisions are incompatible.
        /// </summary>
        public readonly int ProtocolRevision;

        /// <summary>Human-readable build version. Never compared; only reported.</summary>
        public string Version => _version ?? string.Empty;

        public ModuleManifestEntry(string moduleId, int protocolRevision, string version)
        {
            _moduleId = ModuleManifest.NormalizeId(moduleId);
            ProtocolRevision = protocolRevision;
            _version = ModuleManifest.SanitizeField(version);
        }

        /// <summary>False for a blank module id.</summary>
        public bool IsValid => ModuleId.Length > 0;
    }

    /// <summary>
    /// The set of Y4NGZ modules one peer has loaded, and its wire form.
    ///
    /// <para><b>Plain BCL on purpose.</b> Nothing here names an engine or NGO type, so
    /// <c>tests/ModuleHandshakeRegression</c> compiles and executes this exact source rather than
    /// a restatement of it. The NGO-facing half lives in <see cref="ModuleHandshakeService"/>.</para>
    ///
    /// <para><b>Wire format</b> (frozen as of the <c>.v1</c> message names in
    /// <see cref="ModuleHandshakeMessages"/>): entries separated by <c>;</c>, fields within an
    /// entry separated by <c>|</c>, in the order <c>id|protocolRevision|version</c>. Entries are
    /// emitted sorted by id so two peers with the same module set produce byte-identical strings.
    /// A decoder <b>ignores</b> any field past the third and any entry it cannot parse, which is
    /// what lets a later revision add a field without a build that predates it refusing to read
    /// the message at all — the protocol revision, not a parse failure, is what rejects a peer.</para>
    /// </summary>
    public sealed class ModuleManifest
    {
        /// <summary>Separates entries on the wire.</summary>
        public const char EntrySeparator = ';';

        /// <summary>Separates fields within one entry.</summary>
        public const char FieldSeparator = '|';

        private readonly List<ModuleManifestEntry> _entries;

        private ModuleManifest(List<ModuleManifestEntry> entries)
        {
            _entries = entries ?? new List<ModuleManifestEntry>();
        }

        /// <summary>An empty manifest — the honest description of a peer with no Y4NGZ plugins.</summary>
        public static ModuleManifest Empty => new ModuleManifest(new List<ModuleManifestEntry>());

        /// <summary>The entries, sorted by <see cref="ModuleManifestEntry.ModuleId"/>, ordinal.</summary>
        public IReadOnlyList<ModuleManifestEntry> Entries => _entries;

        /// <summary>How many modules this peer reported.</summary>
        public int Count => _entries.Count;

        /// <summary>
        /// Builds a manifest from <paramref name="entries"/>. Invalid entries are dropped and a
        /// duplicate id keeps the first occurrence, so a caller cannot produce a manifest that
        /// says two different things about one module.
        /// </summary>
        public static ModuleManifest Create(IEnumerable<ModuleManifestEntry> entries)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var kept = new List<ModuleManifestEntry>();

            if (entries != null)
            {
                foreach (ModuleManifestEntry entry in entries)
                {
                    if (!entry.IsValid || !seen.Add(entry.ModuleId))
                        continue;
                    kept.Add(entry);
                }
            }

            kept.Sort(static (a, b) => string.CompareOrdinal(a.ModuleId, b.ModuleId));
            return new ModuleManifest(kept);
        }

        /// <summary>The entry for <paramref name="moduleId"/>, or false when this peer lacks it.</summary>
        public bool TryGet(string moduleId, out ModuleManifestEntry entry)
        {
            string id = NormalizeId(moduleId);
            for (int i = 0; i < _entries.Count; i++)
            {
                if (string.Equals(_entries[i].ModuleId, id, StringComparison.Ordinal))
                {
                    entry = _entries[i];
                    return true;
                }
            }

            entry = default;
            return false;
        }

        /// <summary>The wire form. Deterministic for a given module set.</summary>
        public string Encode()
        {
            var builder = new StringBuilder();
            for (int i = 0; i < _entries.Count; i++)
            {
                if (i > 0)
                    builder.Append(EntrySeparator);

                ModuleManifestEntry entry = _entries[i];
                builder.Append(entry.ModuleId);
                builder.Append(FieldSeparator);
                builder.Append(entry.ProtocolRevision.ToString(CultureInfo.InvariantCulture));
                builder.Append(FieldSeparator);
                builder.Append(entry.Version);
            }

            return builder.ToString();
        }

        /// <summary>
        /// Reads a wire form. Never throws and never returns null: a malformed or empty payload
        /// decodes to <see cref="Empty"/>, which the evaluator then reports as "peer has no
        /// modules" rather than as a parse error nobody would see. Unparseable individual entries
        /// are skipped so one bad entry cannot hide the rest.
        /// </summary>
        public static ModuleManifest Decode(string encoded)
        {
            if (string.IsNullOrWhiteSpace(encoded))
                return Empty;

            string[] rawEntries = encoded.Split(EntrySeparator);
            var parsed = new List<ModuleManifestEntry>(rawEntries.Length);

            for (int i = 0; i < rawEntries.Length; i++)
            {
                string raw = rawEntries[i];
                if (string.IsNullOrWhiteSpace(raw))
                    continue;

                // Extra fields past the third are deliberately ignored, not rejected — see the
                // forward-compatibility note on this type.
                string[] fields = raw.Split(FieldSeparator);
                if (fields.Length < 2)
                    continue;

                if (!int.TryParse(
                        fields[1].Trim(),
                        NumberStyles.Integer,
                        CultureInfo.InvariantCulture,
                        out int revision))
                {
                    continue;
                }

                string version = fields.Length >= 3 ? fields[2] : string.Empty;
                var entry = new ModuleManifestEntry(fields[0], revision, version);
                if (entry.IsValid)
                    parsed.Add(entry);
            }

            return Create(parsed);
        }

        /// <summary>Trimmed, lower-cased, invariant. Ids are compared ordinally after this.</summary>
        internal static string NormalizeId(string moduleId)
        {
            if (string.IsNullOrWhiteSpace(moduleId))
                return string.Empty;

            return SanitizeField(moduleId.Trim().ToLowerInvariant());
        }

        /// <summary>
        /// Strips the two separator characters so no field can forge an entry boundary. Replaced
        /// rather than escaped: the fields are ids and version strings that never legitimately
        /// contain either character, and an escape scheme would be one more thing for a
        /// mismatched pair of builds to disagree about.
        /// </summary>
        internal static string SanitizeField(string value)
        {
            if (string.IsNullOrEmpty(value))
                return string.Empty;

            return value
                .Replace(EntrySeparator, '_')
                .Replace(FieldSeparator, '_')
                .Trim();
        }
    }
}
