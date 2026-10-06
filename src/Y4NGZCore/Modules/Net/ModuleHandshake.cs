using System;
using System.Collections.Generic;
using System.Globalization;

namespace Y4NGZCore.Modules.Net
{
    /// <summary>What comparing two peers' module manifests found, for one module.</summary>
    public enum ModuleHandshakeVerdict
    {
        /// <summary>Both peers have this module and speak the same protocol revision.</summary>
        Compatible = 0,

        /// <summary>
        /// The remote peer does not have a module the local peer has. Reported, never fatal —
        /// see the policy note on <see cref="ModuleHandshake"/>.
        /// </summary>
        RemoteMissingModule = 1,

        /// <summary>The local peer does not have a module the remote peer has. Reported, never fatal.</summary>
        LocalMissingModule = 2,

        /// <summary>
        /// Both peers have this module and speak <em>different</em> protocol revisions. Fatal:
        /// the two builds would exchange messages one of them misreads.
        /// </summary>
        ProtocolMismatch = 3,
    }

    /// <summary>One module's comparison result. Ordered by <see cref="Verdict"/> severity.</summary>
    public readonly struct ModuleHandshakeFinding
    {
        private readonly string _moduleId;
        private readonly string _localVersion;
        private readonly string _remoteVersion;

        /// <summary>The module this finding is about.</summary>
        public string ModuleId => _moduleId ?? string.Empty;

        /// <summary>What was found.</summary>
        public readonly ModuleHandshakeVerdict Verdict;

        /// <summary>The local peer's protocol revision, or -1 when it lacks the module.</summary>
        public readonly int LocalRevision;

        /// <summary>The remote peer's protocol revision, or -1 when it lacks the module.</summary>
        public readonly int RemoteRevision;

        /// <summary>The local peer's build version, diagnostic only.</summary>
        public string LocalVersion => _localVersion ?? string.Empty;

        /// <summary>The remote peer's build version, diagnostic only.</summary>
        public string RemoteVersion => _remoteVersion ?? string.Empty;

        /// <summary>
        /// True when this finding must end the connection. Only
        /// <see cref="ModuleHandshakeVerdict.ProtocolMismatch"/> is fatal.
        /// </summary>
        public bool IsFatal => Verdict == ModuleHandshakeVerdict.ProtocolMismatch;

        public ModuleHandshakeFinding(
            string moduleId,
            ModuleHandshakeVerdict verdict,
            int localRevision,
            int remoteRevision,
            string localVersion,
            string remoteVersion)
        {
            _moduleId = ModuleManifest.NormalizeId(moduleId);
            Verdict = verdict;
            LocalRevision = localRevision;
            RemoteRevision = remoteRevision;
            _localVersion = ModuleManifest.SanitizeField(localVersion);
            _remoteVersion = ModuleManifest.SanitizeField(remoteVersion);
        }
    }

    /// <summary>
    /// Compares two peers' <see cref="ModuleManifest"/>s. Pure arithmetic on two lists: no NGO,
    /// no engine, no logging, so <c>tests/ModuleHandshakeRegression</c> runs the shipped source.
    ///
    /// <para><b>The policy, and why it is asymmetric (#613 task 2.2).</b></para>
    ///
    /// <para><em>A protocol-revision mismatch is fatal.</em> Both peers run the module, both
    /// send its named messages, and one of them reads the other's payloads wrong. That is the
    /// silent desynchronisation this handshake exists to make impossible, and there is no
    /// degraded mode: the connection is refused with a message naming the module and both
    /// revisions.</para>
    ///
    /// <para><em>A missing module is reported, not refused.</em> A peer without the plugin runs
    /// none of its code, registers none of its handlers and sends none of its messages — it
    /// cannot misread a payload it never receives. Every Y4NGZ plugin is separately installable
    /// by design (that is the whole point of the DLL split), so refusing here would make an
    /// intentionally supported profile unjoinable, and it would kick every vanilla player out of
    /// a modded host's lobby. What it <em>can</em> produce is a confusing session — a client with
    /// no Ship Systems sees a vanilla ship while the rest of the crew sees a refit one — so both
    /// sides log it and the affected player is told on screen. Reported clearly, and never
    /// silent.</para>
    ///
    /// <para><b>Deterministic ordering.</b> <see cref="Evaluate"/> returns findings sorted by
    /// descending severity then ascending module id, so the same pair of manifests always
    /// produces the same first finding and therefore the same disconnect message.</para>
    /// </summary>
    public static class ModuleHandshake
    {
        /// <summary>The revision value a finding carries for a peer that lacks the module.</summary>
        public const int NoRevision = -1;

        /// <summary>
        /// Every module either peer has, compared. An empty result means the two peers have
        /// identical module sets at identical revisions — including the case where neither has
        /// any Y4NGZ module at all.
        /// </summary>
        public static IReadOnlyList<ModuleHandshakeFinding> Evaluate(
            ModuleManifest local,
            ModuleManifest remote)
        {
            local = local ?? ModuleManifest.Empty;
            remote = remote ?? ModuleManifest.Empty;

            var findings = new List<ModuleHandshakeFinding>();

            for (int i = 0; i < local.Entries.Count; i++)
            {
                ModuleManifestEntry mine = local.Entries[i];
                if (!remote.TryGet(mine.ModuleId, out ModuleManifestEntry theirs))
                {
                    findings.Add(new ModuleHandshakeFinding(
                        mine.ModuleId,
                        ModuleHandshakeVerdict.RemoteMissingModule,
                        mine.ProtocolRevision,
                        NoRevision,
                        mine.Version,
                        string.Empty));
                    continue;
                }

                if (theirs.ProtocolRevision != mine.ProtocolRevision)
                {
                    findings.Add(new ModuleHandshakeFinding(
                        mine.ModuleId,
                        ModuleHandshakeVerdict.ProtocolMismatch,
                        mine.ProtocolRevision,
                        theirs.ProtocolRevision,
                        mine.Version,
                        theirs.Version));
                }
            }

            for (int i = 0; i < remote.Entries.Count; i++)
            {
                ModuleManifestEntry theirs = remote.Entries[i];
                if (local.TryGet(theirs.ModuleId, out _))
                    continue;

                findings.Add(new ModuleHandshakeFinding(
                    theirs.ModuleId,
                    ModuleHandshakeVerdict.LocalMissingModule,
                    NoRevision,
                    theirs.ProtocolRevision,
                    string.Empty,
                    theirs.Version));
            }

            // Descending severity, then ascending id. Stable and total, so the first finding —
            // the one whose text becomes the disconnect reason — never depends on manifest order.
            findings.Sort(static (a, b) =>
            {
                int bySeverity = ((int)b.Verdict).CompareTo((int)a.Verdict);
                return bySeverity != 0
                    ? bySeverity
                    : string.CompareOrdinal(a.ModuleId, b.ModuleId);
            });

            return findings;
        }

        /// <summary>
        /// The one fatal finding that should end the connection, or false when the pair may
        /// proceed. <see cref="Evaluate"/>'s ordering makes this the lowest-id mismatch.
        /// </summary>
        public static bool TryGetFatal(
            IReadOnlyList<ModuleHandshakeFinding> findings,
            out ModuleHandshakeFinding fatal)
        {
            if (findings != null && findings.Count > 0 && findings[0].IsFatal)
            {
                fatal = findings[0];
                return true;
            }

            fatal = default;
            return false;
        }
    }

    /// <summary>
    /// The player-facing and log-facing text for a <see cref="ModuleHandshakeFinding"/>, and the
    /// handshake's own wire names.
    ///
    /// <para>Formatting is separate from <see cref="ModuleHandshake"/> because the two sides need
    /// the same finding phrased from opposite ends: the host writes the sentence the <em>client</em>
    /// reads on its main menu, so the labels are parameters rather than baked in.</para>
    /// </summary>
    public static class ModuleHandshakeMessages
    {
        /// <summary>
        /// Client → host: the joining peer's encoded <see cref="ModuleManifest"/>.
        ///
        /// <para><b>New in #613 task 2.2, and stable from here.</b> Unlike the
        /// <c>LGUShipSystems.*</c> and <c>Y4NGZCompany.StorePurchase*</c> names this handshake
        /// protects, these two were coined by this task, so the <c>.v1</c> suffix is real version
        /// room: a shape change gets <c>.v2</c> and a peer on the old build simply never receives
        /// it, which the announce/verdict timeouts already report as "no Y4NGZ modules".</para>
        /// </summary>
        public const string AnnounceMessage = "Y4NGZ.ModuleHandshake.Announce.v1";

        /// <summary>
        /// Host → client: <c>verdictCode|moduleId|playerFacingText|hostManifest</c>. The host's
        /// own manifest rides along so the client can report the host's missing modules from its
        /// own side rather than only learning about its own.
        /// </summary>
        public const string VerdictMessage = "Y4NGZ.ModuleHandshake.Verdict.v1";

        /// <summary>Label for the module set as a whole, in log lines.</summary>
        public const string LogPrefix = "[Y4NGZ.Handshake]";

        /// <summary>
        /// A one-line sentence describing <paramref name="finding"/> from the reader's point of
        /// view. <paramref name="localLabel"/> names the side that produced the finding and
        /// <paramref name="remoteLabel"/> the other side — the host passes
        /// <c>("the host", "you")</c> when writing a disconnect reason a client will read.
        ///
        /// <para><paramref name="moduleDisplayName"/> is a parameter rather than a lookup because
        /// this layer may name no feature; the caller resolves it through
        /// <c>Y4NGZCore.Lifecycle.ModuleIds.DisplayName</c>. Passing nothing falls back to the raw
        /// id, which is still more useful than a blank.</para>
        ///
        /// <para>Kept short on purpose: it travels as an NGO <c>DisconnectReasonMessage</c> and is
        /// rendered by <c>MenuManager.DisplayMenuNotification</c>, which is a fixed-size panel.</para>
        /// </summary>
        public static string Describe(
            ModuleHandshakeFinding finding,
            string moduleDisplayName,
            string localLabel,
            string remoteLabel)
        {
            localLabel = string.IsNullOrWhiteSpace(localLabel) ? "this side" : localLabel.Trim();
            remoteLabel = string.IsNullOrWhiteSpace(remoteLabel) ? "the other side" : remoteLabel.Trim();

            string module = string.IsNullOrWhiteSpace(moduleDisplayName)
                ? (finding.ModuleId.Length > 0 ? finding.ModuleId : "A Y4NGZ module")
                : moduleDisplayName.Trim();

            switch (finding.Verdict)
            {
                case ModuleHandshakeVerdict.ProtocolMismatch:
                    return $"{module} version mismatch: {localLabel} "
                        + $"{Revision(finding.LocalRevision)} ({Build(finding.LocalVersion)}), "
                        + $"{remoteLabel} {Revision(finding.RemoteRevision)} ({Build(finding.RemoteVersion)}). "
                        + "Install the same version on both machines.";

                case ModuleHandshakeVerdict.RemoteMissingModule:
                    return $"{module} is installed for {localLabel} but not for {remoteLabel}. "
                        + $"{remoteLabel} will not see anything that system does.";

                case ModuleHandshakeVerdict.LocalMissingModule:
                    return $"{module} is installed for {remoteLabel} but not for {localLabel}. "
                        + $"{localLabel} will not see anything that system does.";

                default:
                    return $"{module} matches.";
            }
        }

        private static string Revision(int revision) =>
            revision == ModuleHandshake.NoRevision
                ? "not installed"
                : "protocol r" + revision.ToString(CultureInfo.InvariantCulture);

        private static string Build(string version) =>
            string.IsNullOrWhiteSpace(version) ? "unknown build" : "v" + version;
    }
}
