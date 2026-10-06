using System;
using System.Globalization;
using System.Text;

namespace Y4NGZCore.Modules.Net
{
    /// <summary>
    /// The framing of the host → client verdict payload, split out of
    /// <see cref="ModuleHandshakeService"/> so it can be executed off-engine.
    ///
    /// <para><b>The bug this type exists to make untestable-no-more (#613 task 2.2, V2).</b> The
    /// first implementation built the envelope by hand with
    /// <see cref="ModuleManifest.FieldSeparator"/> — <b>the same character</b>
    /// <see cref="ModuleManifest.Encode"/> puts between an entry's <c>id|revision|version</c> —
    /// and read it back with an unbounded <c>Split</c>. The manifest tail therefore arrived as
    /// its first fragment (<c>"shipsystems"</c>), decoded to <see cref="ModuleManifest.Empty"/>,
    /// and every client evaluated the host as having no modules at all. The failure is silent by
    /// construction: an empty manifest is a legitimate value.</para>
    ///
    /// <para><b>The fix is a count-limited split, not a new separator.</b> The envelope has a
    /// fixed arity, and the last field is free-form, so <c>Split(separator, 4)</c> makes the tail
    /// survive verbatim whatever it contains. A distinct envelope character would have worked too
    /// and was rejected: it would add a second thing <see cref="ModuleManifest.SanitizeField"/>
    /// has to strip from every scalar, and a future field whose sanitiser missed the new
    /// character would reintroduce exactly this bug in a place nobody was looking.</para>
    ///
    /// <para>The three scalar fields are still sanitised, so none of them can contain a separator
    /// and the first three splits are always exact.</para>
    /// </summary>
    public static class ModuleHandshakeEnvelope
    {
        /// <summary>How many fields the envelope has. The last one absorbs the rest of the string.</summary>
        public const int FieldCount = 4;

        /// <summary>Verdict code: nothing fatal. Findings may still be present.</summary>
        public const int CodeOk = 0;

        /// <summary>Verdict code: the client is being disconnected.</summary>
        public const int CodeReject = 1;

        /// <summary>
        /// Frames one verdict. <paramref name="manifestEncoded"/> is passed through untouched —
        /// it is the whole reason the decoder is count-limited.
        /// </summary>
        public static string Encode(int code, string moduleId, string text, string manifestEncoded)
        {
            var payload = new StringBuilder();
            payload.Append(code.ToString(CultureInfo.InvariantCulture));
            payload.Append(ModuleManifest.FieldSeparator);
            payload.Append(ModuleManifest.SanitizeField(moduleId));
            payload.Append(ModuleManifest.FieldSeparator);
            payload.Append(ModuleManifest.SanitizeField(text));
            payload.Append(ModuleManifest.FieldSeparator);
            payload.Append(manifestEncoded ?? string.Empty);
            return payload.ToString();
        }

        /// <summary>
        /// Reads a framed verdict. False for a payload whose leading code is missing or
        /// unparseable; the three other outputs are always assigned.
        ///
        /// <para>A short payload is tolerated field by field rather than rejected outright: a peer
        /// on a build that predates a field should still be understood as far as it goes, for the
        /// same forward-compatibility reason <see cref="ModuleManifest.Decode"/> ignores unknown
        /// trailing fields.</para>
        /// </summary>
        public static bool TryDecode(
            string payload,
            out int code,
            out string moduleId,
            out string text,
            out ModuleManifest manifest)
        {
            code = CodeOk;
            moduleId = string.Empty;
            text = string.Empty;
            manifest = ModuleManifest.Empty;

            if (string.IsNullOrEmpty(payload))
                return false;

            // The count is the whole fix. Without it the manifest's own separators split it apart
            // and fields[3] is the first entry's id.
            string[] fields = payload.Split(ModuleManifest.FieldSeparator, FieldCount);

            if (!int.TryParse(
                    fields[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out code))
            {
                code = CodeOk;
                return false;
            }

            if (fields.Length >= 2)
                moduleId = fields[1];
            if (fields.Length >= 3)
                text = fields[2];
            if (fields.Length >= 4)
                manifest = ModuleManifest.Decode(fields[3]);

            return true;
        }
    }
}
