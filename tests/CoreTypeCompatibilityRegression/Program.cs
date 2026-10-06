using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

internal static class Program
{
    // Reads the built assemblies rather than source text: missing field types can stop
    // Assembly.GetTypes before the plugin initializes. No Unity runtime is required.
    private static int Main(string[] args)
    {
        if (args.Length < 2)
            throw new ArgumentException("Usage: <installed Y4NGZCore.dll> <consumer.dll> [consumer.dll ...]");
        using var coreStream = File.OpenRead(args[0]);
        using var corePe = new PEReader(coreStream);
        var core = corePe.GetMetadataReader();
        string coreName = core.GetString(core.GetAssemblyDefinition().Name);
        if (coreName != "Y4NGZCore") throw new ArgumentException("First argument must be Y4NGZCore.dll");
        var available = new HashSet<string>(core.TypeDefinitions.Select(h => DefinitionName(core, h)));
        int failures = 0;
        foreach (string path in args.Skip(1))
        {
            using var stream = File.OpenRead(path);
            using var pe = new PEReader(stream);
            var reader = pe.GetMetadataReader();
            int checkedTypes = 0;
            foreach (var handle in reader.TypeReferences)
            {
                var type = reader.GetTypeReference(handle);
                EntityHandle scope = type.ResolutionScope;
                while (scope.Kind == HandleKind.TypeReference)
                    scope = reader.GetTypeReference((TypeReferenceHandle)scope).ResolutionScope;
                if (scope.Kind != HandleKind.AssemblyReference ||
                    reader.GetString(reader.GetAssemblyReference((AssemblyReferenceHandle)scope).Name) != coreName)
                    continue;
                checkedTypes++;
                string name = ReferenceName(reader, handle);
                if (available.Contains(name)) continue;
                Console.Error.WriteLine($"FAIL {Path.GetFileName(path)}: installed Core lacks {name}");
                failures++;
            }
            if (checkedTypes == 0) throw new Exception("No Core type references checked in " + path);
            Console.WriteLine($"{Path.GetFileName(path)}: checked {checkedTypes} Core type references against {args[0]}.");
        }
        Console.WriteLine(failures == 0 ? "Core type compatibility PASS" : $"Core type compatibility FAIL: {failures} missing types");
        return failures == 0 ? 0 : 1;
    }

    private static string DefinitionName(MetadataReader reader, TypeDefinitionHandle handle)
    {
        var type = reader.GetTypeDefinition(handle);
        string name = reader.GetString(type.Name);
        return type.IsNested ? DefinitionName(reader, type.GetDeclaringType()) + "/" + name :
            reader.GetString(type.Namespace) + "." + name;
    }

    private static string ReferenceName(MetadataReader reader, TypeReferenceHandle handle)
    {
        var type = reader.GetTypeReference(handle);
        string name = reader.GetString(type.Name);
        return type.ResolutionScope.Kind == HandleKind.TypeReference ?
            ReferenceName(reader, (TypeReferenceHandle)type.ResolutionScope) + "/" + name :
            reader.GetString(type.Namespace) + "." + name;
    }
}
