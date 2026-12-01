using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Y4NGZCore.Lifecycle;
using Y4NGZCore.Modules.Net;
using static TestRun;

namespace Y4NGZCompany.Tests.ModuleHandshakeRegression
{
    /// <summary>
    /// #613 task 2.2. Executes the shipped module-handshake decision: manifest encode/decode and
    /// the accept/reject evaluation that refuses a mismatched lobby.
    /// </summary>
    internal static class Program
    {
        private static int Main(string[] args)
        {
            ManifestRoundTripsAndIsOrderIndependent();
            ManifestDecodeSurvivesGarbage();
            ManifestDecodeIgnoresUnknownTrailingFields();
            ManifestFieldsCannotForgeAnEntryBoundary();

            IdenticalModuleSetsProduceNoFindings();
            DifferentBuildVersionsAtTheSameRevisionAreCompatible();
            ProtocolMismatchIsFatal();
            RevisionSevenPeerIsRefusedByShippedProtocol(args.Length > 0 ? args[0] : null);
            MissingModuleIsReportedButNotFatal();
            FatalOutranksMissingAndIsDeterministic();
            SilentPeerDecodesToNoModulesNotToAgreement();
            NoY4ngzOnEitherSideIsCompatible();

            VerdictEnvelopeRoundTripsAFullManifest();
            VerdictEnvelopeUnboundedSplitIsTheDefectItReplaces();
            VerdictEnvelopeSurvivesShortAndMalformedPayloads();
            VerdictEnvelopeRejectPathCarriesTheModuleAndText();

            RejectionTextNamesTheModuleAndBothSides();
            RelatchRuleIsKeyedOnTheMessagingManager();

            return Exit("ModuleHandshakeRegression");
        }

        // ---- manifest wire form -------------------------------------------------------------

        private static void ManifestRoundTripsAndIsOrderIndependent()
        {
            ModuleManifest a = Manifest(
                (ModuleIds.ShipSystems, 1, "0.1.0"),
                (ModuleIds.Contracted, 1, "0.3.0"));
            ModuleManifest b = Manifest(
                (ModuleIds.Contracted, 1, "0.3.0"),
                (ModuleIds.ShipSystems, 1, "0.1.0"));

            // Sorted on construction, so two peers with the same module set agree byte for byte
            // whatever order their plugins chainloaded in - which is not a detail, because BepInEx
            // load order is exactly what varies between two installs of the same mods.
            AssertEqual(a.Encode(), b.Encode(), "manifest encode is load-order independent");

            ModuleManifest decoded = ModuleManifest.Decode(a.Encode());
            AssertEqual(a.Encode(), decoded.Encode(), "manifest round-trips");
            Assert(decoded.TryGet(ModuleIds.ShipSystems, out ModuleManifestEntry ship),
                "decoded manifest still holds ship systems");
            AssertEqual(1, ship.ProtocolRevision, "decoded revision");
            AssertEqual("0.1.0", ship.Version, "decoded version");
        }

        private static void ManifestDecodeSurvivesGarbage()
        {
            AssertEqual(0, ModuleManifest.Decode(null).Count, "null decodes empty");
            AssertEqual(0, ModuleManifest.Decode("").Count, "blank decodes empty");
            AssertEqual(0, ModuleManifest.Decode("   ").Count, "whitespace decodes empty");
            AssertEqual(0, ModuleManifest.Decode("not a manifest").Count, "junk decodes empty");

            // One unparseable entry must not hide the readable ones: a peer that adds a module we
            // cannot read is still a peer whose OTHER modules we must compare.
            ModuleManifest mixed = ModuleManifest.Decode("shipsystems|1|0.1.0;broken;contracted|x|1");
            AssertEqual(1, mixed.Count, "one bad entry does not discard the good ones");
            Assert(mixed.TryGet(ModuleIds.ShipSystems, out _), "the readable entry survived");
        }

        private static void ManifestDecodeIgnoresUnknownTrailingFields()
        {
            // Forward compatibility: a later revision adding a fourth field must still be READ by
            // this build, so that the protocol revision - not a parse failure - is what decides
            // whether the peers may play together.
            ModuleManifest m = ModuleManifest.Decode("shipsystems|7|9.9.9|somethingnew|andmore");
            Assert(m.TryGet(ModuleIds.ShipSystems, out ModuleManifestEntry e), "future entry read");
            AssertEqual(7, e.ProtocolRevision, "future entry revision read");
            AssertEqual("9.9.9", e.Version, "future entry version read");
        }

        private static void ManifestFieldsCannotForgeAnEntryBoundary()
        {
            ModuleManifest m = Manifest(("ship;systems|evil", 1, "1.0|0;x"));
            string encoded = m.Encode();
            AssertEqual(1, ModuleManifest.Decode(encoded).Count,
                "separator characters in a field cannot smuggle a second entry");
        }

        // ---- evaluation ---------------------------------------------------------------------

        private static void IdenticalModuleSetsProduceNoFindings()
        {
            ModuleManifest local = Manifest((ModuleIds.ShipSystems, 1, "0.1.0"));
            ModuleManifest remote = Manifest((ModuleIds.ShipSystems, 1, "0.1.0"));
            AssertEqual(0, ModuleHandshake.Evaluate(local, remote).Count, "identical sets agree");
        }

        private static void DifferentBuildVersionsAtTheSameRevisionAreCompatible()
        {
            // The load-bearing half of the policy. If Version were compared, every patch release
            // would refuse to play with the release before it - the exact failure this handshake
            // must not introduce while trying to prevent a subtler one.
            ModuleManifest local = Manifest((ModuleIds.ShipSystems, 1, "0.1.0"));
            ModuleManifest remote = Manifest((ModuleIds.ShipSystems, 1, "0.4.2"));

            IReadOnlyList<ModuleHandshakeFinding> findings = ModuleHandshake.Evaluate(local, remote);
            AssertEqual(0, findings.Count, "different builds at one revision are compatible");
            Assert(!ModuleHandshake.TryGetFatal(findings, out _), "and nothing is fatal");
        }

        private static void ProtocolMismatchIsFatal()
        {
            ModuleManifest local = Manifest((ModuleIds.ShipSystems, 1, "0.1.0"));
            ModuleManifest remote = Manifest((ModuleIds.ShipSystems, 2, "0.2.0"));

            IReadOnlyList<ModuleHandshakeFinding> findings = ModuleHandshake.Evaluate(local, remote);
            AssertEqual(1, findings.Count, "one finding for one mismatched module");
            AssertEqual(ModuleHandshakeVerdict.ProtocolMismatch, findings[0].Verdict, "mismatch verdict");
            Assert(findings[0].IsFatal, "a protocol mismatch is fatal");
            Assert(ModuleHandshake.TryGetFatal(findings, out ModuleHandshakeFinding fatal),
                "TryGetFatal finds it");
            AssertEqual(ModuleIds.ShipSystems, fatal.ModuleId, "fatal names the module");
            AssertEqual(1, fatal.LocalRevision, "fatal carries the local revision");
            AssertEqual(2, fatal.RemoteRevision, "fatal carries the remote revision");
        }

        private static void MissingModuleIsReportedButNotFatal()
        {
            ModuleManifest local = Manifest((ModuleIds.ShipSystems, 1, "0.1.0"));

            IReadOnlyList<ModuleHandshakeFinding> remoteless =
                ModuleHandshake.Evaluate(local, ModuleManifest.Empty);
            AssertEqual(1, remoteless.Count, "the peer's gap is reported");
            AssertEqual(ModuleHandshakeVerdict.RemoteMissingModule, remoteless[0].Verdict, "remote gap");
            Assert(!remoteless[0].IsFatal, "a missing module never ends the connection");
            AssertEqual(ModuleHandshake.NoRevision, remoteless[0].RemoteRevision, "no remote revision");
            Assert(!ModuleHandshake.TryGetFatal(remoteless, out _), "nothing fatal");

            IReadOnlyList<ModuleHandshakeFinding> localless =
                ModuleHandshake.Evaluate(ModuleManifest.Empty, local);
            AssertEqual(1, localless.Count, "our own gap is reported");
            AssertEqual(ModuleHandshakeVerdict.LocalMissingModule, localless[0].Verdict, "local gap");
            Assert(!localless[0].IsFatal, "and it is not fatal either");
        }

        private static void FatalOutranksMissingAndIsDeterministic()
        {
            ModuleManifest local = Manifest(
                (ModuleIds.ShipSystems, 1, "a"),
                (ModuleIds.Contracted, 1, "a"),
                (ModuleIds.Cctv, 1, "a"));
            ModuleManifest remote = Manifest(
                (ModuleIds.ShipSystems, 2, "b"),
                (ModuleIds.Contracted, 2, "b"));

            IReadOnlyList<ModuleHandshakeFinding> findings = ModuleHandshake.Evaluate(local, remote);
            AssertEqual(3, findings.Count, "two mismatches and one gap");

            // Severity first, then ordinal id. The first finding becomes the disconnect reason, so
            // it must not depend on which order the manifests happened to list their modules in.
            AssertEqual(ModuleHandshakeVerdict.ProtocolMismatch, findings[0].Verdict, "fatal first");
            AssertEqual(ModuleHandshakeVerdict.ProtocolMismatch, findings[1].Verdict, "fatal second");
            AssertEqual(ModuleIds.Contracted, findings[0].ModuleId, "lowest id among the fatals wins");
            AssertEqual(ModuleIds.ShipSystems, findings[1].ModuleId, "then the next id");
            AssertEqual(ModuleHandshakeVerdict.RemoteMissingModule, findings[2].Verdict, "gap last");
            AssertEqual(ModuleIds.Cctv, findings[2].ModuleId, "and it is the module only we have");
        }

        private static void SilentPeerDecodesToNoModulesNotToAgreement()
        {
            // The fail-safe. A peer that never answers is handled by decoding "" - and that must
            // come out as "has nothing", never as "matches whatever we have".
            ModuleManifest local = Manifest((ModuleIds.ShipSystems, 1, "0.1.0"));
            IReadOnlyList<ModuleHandshakeFinding> findings =
                ModuleHandshake.Evaluate(local, ModuleManifest.Decode(string.Empty));

            AssertEqual(1, findings.Count, "silence is reported, not treated as agreement");
            AssertEqual(ModuleHandshakeVerdict.RemoteMissingModule, findings[0].Verdict, "silence == missing");
        }

        private static void NoY4ngzOnEitherSideIsCompatible()
        {
            AssertEqual(0, ModuleHandshake.Evaluate(ModuleManifest.Empty, ModuleManifest.Empty).Count,
                "two vanilla peers agree");
            AssertEqual(0, ModuleHandshake.Evaluate(null, null).Count, "and nulls do not throw");
        }

        // ---- verdict envelope framing ---------------------------------------------------------

        /// <summary>
        /// The regression this type exists for. The host frames
        /// <c>code|moduleId|text|hostManifest</c> with the same separator
        /// <see cref="ModuleManifest.Encode"/> puts between an entry's own fields, so the manifest
        /// tail only survives because the decoder's split is count-limited.
        /// </summary>
        private static void VerdictEnvelopeRoundTripsAFullManifest()
        {
            ModuleManifest host = Manifest(
                (ModuleIds.ShipSystems, 1, "0.1.0"),
                (ModuleIds.Contracted, 1, "0.3.0"),
                (ModuleIds.Cctv, 1, "1.0.1"));

            string payload = ModuleHandshakeEnvelope.Encode(
                ModuleHandshakeEnvelope.CodeOk, string.Empty, string.Empty, host.Encode());

            Assert(
                ModuleHandshakeEnvelope.TryDecode(
                    payload, out int code, out string moduleId, out string text,
                    out ModuleManifest decoded),
                "a well-formed envelope decodes");

            AssertEqual(ModuleHandshakeEnvelope.CodeOk, code, "envelope code");
            AssertEqual(string.Empty, moduleId, "envelope module id");
            AssertEqual(string.Empty, text, "envelope text");

            // The whole point: all three modules survive, not just the first fragment.
            AssertEqual(3, decoded.Count, "the full host manifest survives the envelope");
            AssertEqual(host.Encode(), decoded.Encode(), "and round-trips byte for byte");
            Assert(decoded.TryGet(ModuleIds.ShipSystems, out ModuleManifestEntry ship), "ship present");
            AssertEqual(1, ship.ProtocolRevision, "ship revision survived");
            Assert(decoded.TryGet(ModuleIds.Cctv, out ModuleManifestEntry cctv), "cctv present");
            AssertEqual("1.0.1", cctv.Version, "the LAST entry's version survived");

            // And the client's evaluation against it is the real consequence: a client with the
            // same three modules must find nothing wrong. Before the fix this produced three
            // spurious "the host does not have X" findings on every single connection.
            AssertEqual(0, ModuleHandshake.Evaluate(host, decoded).Count,
                "a matched pair evaluates clean through the envelope");
        }

        /// <summary>
        /// Negative control. Proves the old decoder — an unbounded <c>Split</c> — actually loses
        /// the manifest, so the count-limited split above is load-bearing and not decoration.
        /// </summary>
        private static void VerdictEnvelopeUnboundedSplitIsTheDefectItReplaces()
        {
            ModuleManifest host = Manifest(
                (ModuleIds.ShipSystems, 1, "0.1.0"),
                (ModuleIds.Contracted, 1, "0.3.0"),
                (ModuleIds.Cctv, 1, "1.0.1"));

            string payload = ModuleHandshakeEnvelope.Encode(
                ModuleHandshakeEnvelope.CodeOk, string.Empty, string.Empty, host.Encode());

            // Exactly what the shipped OnVerdict used to do.
            string[] naive = payload.Split(ModuleManifest.FieldSeparator);
            string naiveTail = naive.Length >= 4 ? naive[3] : string.Empty;
            ModuleManifest naiveManifest = ModuleManifest.Decode(naiveTail);

            AssertEqual(0, naiveManifest.Count,
                "the unbounded split decodes the host manifest as EMPTY — this is the defect");
            Assert(naiveTail != host.Encode(),
                "the unbounded split's tail is a fragment, not the manifest");

            // And the consequence it produced: three false "the host is missing X" findings.
            AssertEqual(3, ModuleHandshake.Evaluate(host, naiveManifest).Count,
                "which made a perfectly matched pair report three false gaps");

            // The fixed decoder, on the identical payload.
            ModuleHandshakeEnvelope.TryDecode(payload, out _, out _, out _, out ModuleManifest fixedManifest);
            AssertEqual(3, fixedManifest.Count, "the count-limited split recovers all three");
        }

        private static void VerdictEnvelopeSurvivesShortAndMalformedPayloads()
        {
            Assert(
                !ModuleHandshakeEnvelope.TryDecode(null, out _, out _, out _, out _),
                "null payload is refused");
            Assert(
                !ModuleHandshakeEnvelope.TryDecode("", out _, out _, out _, out _),
                "empty payload is refused");
            Assert(
                !ModuleHandshakeEnvelope.TryDecode("notanumber|x|y|z", out _, out _, out _, out _),
                "an unparseable code is refused");

            // Forward compatibility: a build that predates a field still reads what it can.
            Assert(
                ModuleHandshakeEnvelope.TryDecode("0", out int code, out string id, out string text,
                    out ModuleManifest manifest),
                "a code-only payload still decodes");
            AssertEqual(ModuleHandshakeEnvelope.CodeOk, code, "short payload code");
            AssertEqual(string.Empty, id, "short payload module id defaults");
            AssertEqual(string.Empty, text, "short payload text defaults");
            AssertEqual(0, manifest.Count, "short payload manifest defaults to empty");
        }

        private static void VerdictEnvelopeRejectPathCarriesTheModuleAndText()
        {
            var fatal = new ModuleHandshakeFinding(
                ModuleIds.ShipSystems, ModuleHandshakeVerdict.ProtocolMismatch, 1, 2, "0.1.0", "0.2.0");
            string reason = ModuleHandshakeMessages.Describe(
                fatal, ModuleIds.DisplayName(fatal.ModuleId), "the host", "you");

            ModuleManifest host = Manifest((ModuleIds.ShipSystems, 1, "0.1.0"));
            string payload = ModuleHandshakeEnvelope.Encode(
                ModuleHandshakeEnvelope.CodeReject, ModuleIds.ShipSystems, reason, host.Encode());

            Assert(
                ModuleHandshakeEnvelope.TryDecode(
                    payload, out int code, out string moduleId, out string text,
                    out ModuleManifest decoded),
                "a rejection envelope decodes");

            AssertEqual(ModuleHandshakeEnvelope.CodeReject, code, "reject code survives");
            AssertEqual(ModuleIds.ShipSystems, moduleId, "reject module id survives");
            AssertEqual(reason, text, "the player-facing sentence survives intact");
            AssertEqual(1, decoded.Count, "and the host manifest still rides along");
        }

        // ---- player-facing text --------------------------------------------------------------

        private static void RejectionTextNamesTheModuleAndBothSides()
        {
            var fatal = new ModuleHandshakeFinding(
                ModuleIds.ShipSystems, ModuleHandshakeVerdict.ProtocolMismatch, 1, 2, "0.1.0", "0.2.0");

            // This exact string travels as the NGO DisconnectReasonMessage and is what the kicked
            // player reads on the main menu, so it has to name the module, both revisions and both
            // sides - a bare "version mismatch" is the unactionable message this replaces.
            string text = ModuleHandshakeMessages.Describe(
                fatal, ModuleIds.DisplayName(fatal.ModuleId), "the host", "you");
            AssertContains(text, "Y4NGZ Ship Systems", "rejection names the module");
            AssertContains(text, "the host", "rejection names the host side");
            AssertContains(text, "you", "rejection names the client side");
            AssertContains(text, "r1", "rejection names the host revision");
            AssertContains(text, "r2", "rejection names the client revision");
            AssertContains(text, "v0.1.0", "rejection names the host build");
            AssertContains(text, "v0.2.0", "rejection names the client build");

            Assert(!text.Contains(ModuleManifest.FieldSeparator),
                "rejection text carries no field separator, so it survives the verdict payload");
            Assert(text.Length <= 200,
                $"rejection text fits a menu notification (was {text.Length})");
        }

        private static void RelatchRuleIsKeyedOnTheMessagingManager()
        {
            // Restated here because the handshake's own registration rides the same latch as every
            // other Y4NGZ named message, and #435 is the bug that makes a SECOND lobby stop
            // receiving. The rule: relatch whenever the live messaging manager is not the latched
            // one, by reference.
            object first = new object();
            object second = new object();

            Assert(NamedMessageLatch.ShouldRelatch(first, null), "first session latches");
            Assert(!NamedMessageLatch.ShouldRelatch(first, first), "same manager does not relatch");
            Assert(NamedMessageLatch.ShouldRelatch(second, first), "second lobby relatches");
            Assert(!NamedMessageLatch.ShouldRelatch(null, first), "no live manager, nothing to do");
        }

        private static void RevisionSevenPeerIsRefusedByShippedProtocol(string suppliedPath)
        {
            const string row = "[S7f-P1] RevisionSevenPeerIsRefusedByShippedProtocol";
            string path = suppliedPath ?? Path.Combine(RepoRoot.Find(), "src", "Y4NGZShipSystems", "bin", "Debug", "Y4NGZShipSystems.dll");
            if (!File.Exists(path))
            {
                Assert(false, row + " requires the built Debug ShipSystems DLL, or a supplied DLL path: " + path);
                return;
            }

            int revision;
            try
            {
                revision = ReadShipSystemsProtocolRevision(path);
            }
            catch (Exception exception)
            {
                Assert(false, row + " cannot read the protocol revision from " + path + ": " + exception.Message);
                return;
            }

            int failuresBefore = Failures;
            ModuleManifest local = Manifest((ModuleIds.ShipSystems, revision, "current"));
            ModuleManifest remote = Manifest((ModuleIds.ShipSystems, 7, "older-revision"));
            var findings = ModuleHandshake.Evaluate(local, remote);
            AssertEqual(1, findings.Count, row + " the shipped protocol must refuse a revision-7 peer");
            if (findings.Count != 1) return;
            AssertEqual(ModuleHandshakeVerdict.ProtocolMismatch, findings[0].Verdict, row + " must report a protocol mismatch");
            Assert(findings[0].IsFatal, row + " must not allow peers on an incompatible message set into the lobby");
            Assert(ModuleHandshake.TryGetFatal(findings, out ModuleHandshakeFinding fatal), row + " must select the fatal refusal");
            AssertEqual(ModuleIds.ShipSystems, fatal.ModuleId, row + " must identify ShipSystems");
            AssertEqual(revision, fatal.LocalRevision, row + " must preserve the compiled local revision");
            AssertEqual(7, fatal.RemoteRevision, row + " must preserve the peer's revision");
            if (Failures == failuresBefore)
                Console.WriteLine($"PASS {row}: compiled revision {revision} versus 7 ({path})");
        }

        private static int ReadShipSystemsProtocolRevision(string path)
        {
            using var stream = File.OpenRead(path);
            using var pe = new PEReader(stream);
            MetadataReader metadata = pe.GetMetadataReader();
            if (metadata.GetString(metadata.GetAssemblyDefinition().Name) != "Y4NGZShipSystems")
                throw new InvalidDataException("Expected the ShipSystems assembly.");
            foreach (TypeDefinitionHandle typeHandle in metadata.TypeDefinitions)
            {
                TypeDefinition type = metadata.GetTypeDefinition(typeHandle);
                if (metadata.GetString(type.Namespace) != "Y4NGZCompany.ShipSystems" ||
                    metadata.GetString(type.Name) != "ShipSystemsPlugin")
                    continue;
                foreach (FieldDefinitionHandle fieldHandle in type.GetFields())
                {
                    FieldDefinition field = metadata.GetFieldDefinition(fieldHandle);
                    if (metadata.GetString(field.Name) != "ShipSystemsProtocolRevision") continue;
                    ConstantHandle valueHandle = field.GetDefaultValue();
                    if (valueHandle.IsNil) throw new InvalidDataException("ShipSystemsProtocolRevision has no constant value.");
                    Constant value = metadata.GetConstant(valueHandle);
                    if (value.TypeCode != ConstantTypeCode.Int32)
                        throw new InvalidDataException("ShipSystemsProtocolRevision is not an Int32 constant.");
                    return metadata.GetBlobReader(value.Value).ReadInt32();
                }
            }
            throw new InvalidDataException("ShipSystemsPlugin.ShipSystemsProtocolRevision was not found.");
        }

        // ---- helpers -------------------------------------------------------------------------

        private static ModuleManifest Manifest(params (string Id, int Revision, string Version)[] entries)
        {
            var built = new List<ModuleManifestEntry>();
            foreach ((string id, int revision, string version) in entries)
                built.Add(new ModuleManifestEntry(id, revision, version));
            return ModuleManifest.Create(built);
        }

        private static void AssertEqual<T>(T expected, T actual, string what)
        {
            if (EqualityComparer<T>.Default.Equals(expected, actual))
                return;
            Fail($"{what} — expected '{expected}', got '{actual}'");
        }

        private static void AssertContains(string haystack, string needle, string what)
        {
            if (haystack != null && haystack.IndexOf(needle, StringComparison.Ordinal) >= 0)
                return;
            Fail($"{what} — '{needle}' not in '{haystack}'");
        }
    }
}
