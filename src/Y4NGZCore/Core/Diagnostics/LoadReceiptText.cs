using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;

namespace Y4NGZCore.Diagnostics
{
    /// <summary>One bundle's state in a load receipt, read without loading anything.</summary>
    public enum BundleState
    {
        /// <summary>The plugin has loaded the bundle. Prints <c>loaded</c>.</summary>
        Loaded,

        /// <summary>The bundle's file is absent from every folder its loader reads. Prints <c>missing</c>.</summary>
        Missing,

        /// <summary>
        /// The file is present and its loader has not attempted it yet: it loads on first use, or its
        /// feature is off. Prints <c>later</c>.
        /// </summary>
        Later,

        /// <summary>
        /// The file is present but its loader already attempted it and the load was refused or the
        /// bundle rejected; that refusal logs its own line. Prints <c>failed</c>.
        /// </summary>
        Failed,
    }

    /// <summary>
    /// The text of a plugin's load receipt,
    /// <c>[tag] Receipt: version=… stamp=… bundles=file:state,… optional=guid:version,…</c>, built from
    /// values the caller has already read, so the off-engine rows build the line the game prints.
    /// </summary>
    internal static class LoadReceiptText
    {
        internal const string Unknown = "unknown";

        /// <summary>
        /// The receipt line. Each bundle reads <c>loaded</c>, <c>missing</c>, <c>later</c> or
        /// <c>failed</c> (<see cref="BundleState"/>). An optional mod with a null version reads
        /// <c>absent</c>; an empty or null list reads <c>none</c>.
        /// </summary>
        internal static string Build(
            string tag,
            string version,
            string stamp,
            IEnumerable<KeyValuePair<string, BundleState>> bundles,
            IEnumerable<KeyValuePair<string, string>> optional)
        {
            var bundleText = new List<string>();
            if (bundles != null)
            {
                foreach (KeyValuePair<string, BundleState> bundle in bundles)
                    bundleText.Add(bundle.Key + ":" + StateText(bundle.Value));
            }

            var optionalText = new List<string>();
            if (optional != null)
            {
                foreach (KeyValuePair<string, string> mod in optional)
                    optionalText.Add(mod.Key + ":" + (mod.Value ?? "absent"));
            }

            return $"[{tag}] Receipt: version={version ?? Unknown} stamp={stamp ?? Unknown} "
                + $"bundles={Join(bundleText)} optional={Join(optionalText)}";
        }

        /// <summary>
        /// The first 12 lowercase hex characters of the SHA-256 of the file at <paramref name="path"/>,
        /// the value Pilot's <c>lc_mods</c> reports as <c>sha256_12</c>. <c>unknown</c> when the path is
        /// blank or the file cannot be read; never throws.
        /// </summary>
        internal static string Stamp(string path)
        {
            if (string.IsNullOrEmpty(path))
                return Unknown;

            try
            {
                using (FileStream stream = File.OpenRead(path))
                using (SHA256 sha = SHA256.Create())
                    return BitConverter.ToString(sha.ComputeHash(stream), 0, 6).Replace("-", string.Empty).ToLowerInvariant();
            }
            catch (Exception)
            {
                // The receipt line carries the failure: stamp=unknown.
                return Unknown;
            }
        }

        /// <summary>Major.Minor.Build of <paramref name="version"/>, Build 0 when unset; <c>unknown</c> for null.</summary>
        internal static string FormatVersion(Version version)
        {
            return version == null ? Unknown : $"{version.Major}.{version.Minor}.{Math.Max(version.Build, 0)}";
        }

        private static string StateText(BundleState state)
        {
            switch (state)
            {
                case BundleState.Loaded:
                    return "loaded";
                case BundleState.Missing:
                    return "missing";
                case BundleState.Failed:
                    return "failed";
                default:
                    return "later";
            }
        }

        private static string Join(List<string> items)
        {
            return items.Count == 0 ? "none" : string.Join(",", items);
        }
    }
}
