using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace Y4NGZCore.Moons
{
    /// <summary>
    /// What the fuel and contract moon-row writers share: finding the moon name on a catalogue row,
    /// matching an alias there, resolving duplicate aliases, and what both optional terminal adapters
    /// look up in other terminal mods (catalogue type names, the TerminalStuff assembly, the checks
    /// on its reflected members). System types only, so test projects can link it.
    /// </summary>
    internal static class MoonRowText
    {
        private const string TerminalStuffAssemblyName = "darmuhsTerminalStuff";

        /// <summary>
        /// One alias a row may print a moon under. <see cref="ConflictKey"/> decides whether two
        /// entries for the same alias agree; <see cref="Payload"/> is what the caller prints for it.
        /// </summary>
        internal readonly struct Candidate<TPayload>
        {
            internal Candidate(string alias, string conflictKey, TPayload payload)
            {
                Alias = alias;
                ConflictKey = conflictKey;
                Payload = payload;
            }

            internal string Alias { get; }
            internal string ConflictKey { get; }
            internal TPayload Payload { get; }
        }

        /// <summary>
        /// The index of the moon name on a catalogue row <c>* Name</c>, after any leading rich-text
        /// tags and spaces on either side of the asterisk; -1 for a row that is not a moon row.
        /// </summary>
        internal static int FindMoonNameStart(string line)
        {
            if (string.IsNullOrWhiteSpace(line))
                return -1;

            int index = SkipWhitespaceAndRichTextTags(line, 0);
            if (index >= line.Length || line[index] != '*')
                return -1;

            index = SkipWhitespaceAndRichTextTags(line, index + 1);
            return index < line.Length ? index : -1;
        }

        private static int SkipWhitespaceAndRichTextTags(string line, int index)
        {
            while (index < line.Length)
            {
                while (index < line.Length && char.IsWhiteSpace(line[index]))
                    index++;

                if (index >= line.Length || line[index] != '<')
                    return index;

                int tagEnd = line.IndexOf('>', index + 1);
                if (tagEnd < 0)
                    return line.Length;

                index = tagEnd + 1;
            }

            return index;
        }

        /// <summary>
        /// True when <paramref name="alias"/> starts at <paramref name="moonNameStart"/> (any case) and
        /// the name ends there: the line ends or the next character cannot continue a name.
        /// </summary>
        internal static bool MatchesAtMoonName(string line, int moonNameStart, string alias)
        {
            if (moonNameStart < 0 || moonNameStart + alias.Length > line.Length)
                return false;
            if (line.IndexOf(alias, moonNameStart, StringComparison.OrdinalIgnoreCase) != moonNameStart)
                return false;

            int end = moonNameStart + alias.Length;
            return end >= line.Length || !IsNameCharacter(line[end]);
        }

        private static bool IsNameCharacter(char value)
        {
            return char.IsLetterOrDigit(value) || value == '_' || value == '-';
        }

        /// <summary>
        /// One entry per alias (ignoring case), longest alias first, then alphabetical. The first
        /// entry of an alias is kept; an alias whose later entries disagree with it under
        /// <paramref name="conflictComparer"/> is dropped entirely, because two moons that share a
        /// display name must show nothing rather than the wrong moon's text.
        /// </summary>
        internal static List<Candidate<TPayload>> DedupeLongestFirst<TPayload>(
            List<Candidate<TPayload>> candidates, StringComparer conflictComparer)
        {
            var kept = new List<Candidate<TPayload>>();
            var positions = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var conflicting = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < candidates.Count; i++)
            {
                Candidate<TPayload> candidate = candidates[i];
                if (!positions.TryGetValue(candidate.Alias, out int existing))
                {
                    positions.Add(candidate.Alias, kept.Count);
                    kept.Add(candidate);
                }
                else if (!conflictComparer.Equals(kept[existing].ConflictKey, candidate.ConflictKey))
                {
                    conflicting.Add(candidate.Alias);
                }
            }

            if (conflicting.Count > 0)
                kept.RemoveAll(candidate => conflicting.Contains(candidate.Alias));

            // Longest alias first, so "Experimentation" is tried before a pack's "Exper".
            kept.Sort((left, right) =>
            {
                int byLength = right.Alias.Length.CompareTo(left.Alias.Length);
                return byLength != 0
                    ? byLength
                    : string.Compare(left.Alias, right.Alias, StringComparison.OrdinalIgnoreCase);
            });

            return kept;
        }

        /// <summary>
        /// The terminal mods that render their own moon catalogue and never call
        /// <c>Terminal.TextPostProcess</c>; each fuel and contract adapter patches
        /// <c>GetNodeText</c> on whichever of these types is loaded.
        /// </summary>
        internal static readonly string[] CatalogueTypeNames =
        {
            "TerminalUtils.Nodes.MoonCatalogue",
            "TerminalFormatter.Nodes.Moons",
        };

        /// <summary>The loaded TerminalStuff assembly, or null when it is not installed.</summary>
        internal static Assembly FindTerminalStuffAssembly()
        {
            return AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a => a.GetName().Name == TerminalStuffAssemblyName);
        }

        /// <summary>A readable, non-indexer string property.</summary>
        internal static bool IsStringProperty(PropertyInfo property) => property != null
            && property.CanRead && property.PropertyType == typeof(string)
            && property.GetIndexParameters().Length == 0;

        /// <summary>
        /// Moons Plus's concealment placeholders: a label or price on one would hint at what the
        /// route hides.
        /// </summary>
        internal static bool IsConcealed(string name) =>
            string.IsNullOrEmpty(name) || name == "[ ??? ]" || name == "[ROUTE LOCKED]";
    }
}
