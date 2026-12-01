using System;
using System.IO;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Y4NGZCore.Lifecycle;
using Y4NGZCore.Modules.Net;

namespace Y4NGZCompany.Tests.ShipTurretRegression
{
    // #1760 W15-A row R8: the shot result's layout changed, so Ship Systems' protocol revision moved from 12 to 13, and Core's
    // handshake (the shipped comparison, linked) refuses a revision-12 peer before it can misread a 76-byte payload.
    // #1904 S2: the refit's RefitState and RefitTransition payloads carry the Wider side, so the revision moved from 13 to
    // 14; a revision-13 peer, which writes no side, is refused as well.
    internal static class RevisionChecks
    {
        private const int ShellRevision = 14;

        internal static void ShellProtocolRevisionRefusesARevisionTwelvePeer()
        {
            string dllPath = Path.Combine(RepoRoot.Find(), "src", "Y4NGZShipSystems", "bin", "Debug", "Y4NGZShipSystems.dll");
            Check.That(File.Exists(dllPath), "the built Y4NGZShipSystems.dll is missing at " + dllPath + " (build src/Y4NGZShipSystems first)");

            int revision = ReadProtocolRevision(dllPath);
            Check.Equal(ShellRevision, revision, "the built Ship Systems protocol revision must be 14 (the refit payloads' Wider side)");

            foreach (int older in new[] { 12, 13 })
            {
                var findings = ModuleHandshake.Evaluate(Manifest(revision), Manifest(older));
                Check.Equal(1, findings.Count, "a revision 14 host against a revision " + older + " client must produce one finding");
                Check.Equal(ModuleHandshakeVerdict.ProtocolMismatch, findings[0].Verdict, "14 versus " + older + " must be a protocol mismatch");
                Check.That(findings[0].IsFatal, "14 versus " + older + " must be fatal: the connection is refused");
                Check.That(ModuleHandshake.TryGetFatal(findings, out ModuleHandshakeFinding fatal), "the fatal finding must be selected");
                Check.Equal(ModuleIds.ShipSystems, fatal.ModuleId, "the refusal must name Ship Systems");
                Check.Equal(ShellRevision, fatal.LocalRevision, "the refusal must carry the local revision");
                Check.Equal(older, fatal.RemoteRevision, "the refusal must carry the peer's revision");
            }

            var matched = ModuleHandshake.Evaluate(Manifest(revision), Manifest(ShellRevision));
            Check.Equal(0, matched.Count, "14 versus 14 must be compatible");
            Check.That(!ModuleHandshake.TryGetFatal(matched, out _), "14 versus 14 must not be fatal");
        }

        private static ModuleManifest Manifest(int revision)
        {
            return ModuleManifest.Create(new[] { new ModuleManifestEntry(ModuleIds.ShipSystems, revision, "test") });
        }

        // The compile-time constant, read from metadata as tests/ModuleHandshakeRegression does: the DLL is not loaded.
        private static int ReadProtocolRevision(string path)
        {
            using FileStream stream = File.OpenRead(path);
            using var pe = new PEReader(stream);
            MetadataReader metadata = pe.GetMetadataReader();
            foreach (TypeDefinitionHandle typeHandle in metadata.TypeDefinitions)
            {
                TypeDefinition type = metadata.GetTypeDefinition(typeHandle);
                if (metadata.GetString(type.Namespace) != "Y4NGZCompany.ShipSystems" || metadata.GetString(type.Name) != "ShipSystemsPlugin")
                    continue;

                foreach (FieldDefinitionHandle fieldHandle in type.GetFields())
                {
                    FieldDefinition field = metadata.GetFieldDefinition(fieldHandle);
                    if (metadata.GetString(field.Name) != "ShipSystemsProtocolRevision")
                        continue;

                    ConstantHandle valueHandle = field.GetDefaultValue();
                    Check.That(!valueHandle.IsNil, "ShipSystemsProtocolRevision must be a compile-time constant");
                    Constant value = metadata.GetConstant(valueHandle);
                    Check.That(value.TypeCode == ConstantTypeCode.Int32, "ShipSystemsProtocolRevision must be an Int32 constant");
                    return metadata.GetBlobReader(value.Value).ReadInt32();
                }
            }

            throw new CheckFailedException("ShipSystemsPlugin.ShipSystemsProtocolRevision was not found in " + path);
        }
    }
}
