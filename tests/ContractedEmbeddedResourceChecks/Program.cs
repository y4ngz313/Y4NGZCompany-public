using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using static TestRun;

namespace ContractedEmbeddedResourceChecks
{
    /// <summary>
    /// Reads a built Y4NGZCompany.dll's manifest resources, without loading it, and checks that every sprite
    /// EmbeddedSprites.Load asks for by logical name is embedded in the DLL as a PNG. The DLL path is the first
    /// argument; without it the suite fails.
    /// </summary>
    internal static class Program
    {
        private static readonly string[] SpriteResources =
        {
            "PerformanceReportIcons.FinalQuotaArrowUp.png",
            "PerformanceReportIcons.FinalQuotaArrowDown.png",
            "ShadowRaidIcons.ShadowRaidDrill.png",
            "ShadowRaidIcons.BlacksiteHardDrive.png",
        };

        private static readonly byte[] PngSignature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

        private static int Main(string[] args)
        {
            if (args.Length < 1 || !File.Exists(args[0]))
            {
                Fail("usage: ContractedEmbeddedResourceChecks <path to built Y4NGZCompany.dll>; got "
                    + (args.Length < 1 ? "no path" : "'" + args[0] + "', which does not exist"));
                return Exit("ContractedEmbeddedResourceChecks");
            }

            Dictionary<string, byte[]> embedded = ReadEmbeddedResources(args[0]);
            foreach (string name in SpriteResources)
            {
                if (!embedded.TryGetValue(name, out byte[] data))
                {
                    Fail($"{name} is not embedded in {args[0]}");
                    continue;
                }

                if (StartsWith(data, PngSignature))
                    Pass($"{name} is embedded as a PNG ({data.Length} bytes)");
                else
                    Fail($"{name} is embedded but its {data.Length} bytes do not start with the PNG signature");
            }

            return Exit("ContractedEmbeddedResourceChecks");
        }

        // Logical name -> bytes of every resource stored in the DLL itself; a linked or forwarded resource is skipped.
        private static Dictionary<string, byte[]> ReadEmbeddedResources(string dllPath)
        {
            var resources = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            using FileStream stream = File.OpenRead(dllPath);
            using var pe = new PEReader(stream);
            MetadataReader metadata = pe.GetMetadataReader();
            DirectoryEntry directory = pe.PEHeaders.CorHeader.ResourcesDirectory;
            foreach (ManifestResourceHandle handle in metadata.ManifestResources)
            {
                ManifestResource resource = metadata.GetManifestResource(handle);
                if (!resource.Implementation.IsNil)
                    continue;

                PEMemoryBlock block = pe.GetSectionData(directory.RelativeVirtualAddress);
                BlobReader reader = block.GetReader((int)resource.Offset, block.Length - (int)resource.Offset);
                int length = reader.ReadInt32();
                resources[metadata.GetString(resource.Name)] = reader.ReadBytes(length);
            }

            return resources;
        }

        private static bool StartsWith(byte[] data, byte[] prefix)
        {
            if (data.Length < prefix.Length)
                return false;
            for (int i = 0; i < prefix.Length; i++)
            {
                if (data[i] != prefix[i])
                    return false;
            }

            return true;
        }
    }
}
