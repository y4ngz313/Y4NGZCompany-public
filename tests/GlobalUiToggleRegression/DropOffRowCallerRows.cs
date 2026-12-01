using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// The drop-off rows' one way in, read from the compiled Debug Y4NGZUI.dll: a row posts only from Hairline's scrap
    /// drop-off, never from a pick-up or anything else. The posting methods are PickupRowsHud's methods that call the rows
    /// view's Post; every call to one from outside PickupRowsHud must come from HairlineDropOffAttachment, at least one
    /// must, and nothing outside PickupRowsHud calls the view's Post itself. Every message starts with its row id (DR2:).
    /// </summary>
    internal static class DropOffRowCallerRows
    {
        private const string Presenter = "Y4NGZUI.PickupRowsHud";
        private const string Poster = "Y4NGZUI.Themes.Hairline.HairlineDropOffAttachment";
        private const string View = "Y4NGZCompany.Experience.UITheme.IHudPickupRowsView";

        internal static void Run(Action<bool, string> assert)
        {
            string path = Path.Combine(RepoRoot.Find(), "src", "Y4NGZUI", "bin", "Debug", "Y4NGZUI.dll");
            if (!File.Exists(path))
            {
                assert(false, $"DR2: build Y4NGZUI in Debug before this suite: {path} is missing.");
                return;
            }

            using var stream = File.OpenRead(path);
            using var pe = new PEReader(stream);
            MetadataReader reader = pe.GetMetadataReader();

            var posting = new HashSet<MethodDefinitionHandle>();
            foreach (TypeDefinitionHandle handle in reader.TypeDefinitions)
            {
                TypeDefinition type = reader.GetTypeDefinition(handle);
                if (OuterName(reader, type) != Presenter)
                    continue;
                foreach (MethodDefinitionHandle method in type.GetMethods())
                {
                    foreach (int token in CallTokens(pe, reader, method))
                    {
                        if (IsViewPost(reader, MetadataTokens.EntityHandle(token)))
                            posting.Add(method);
                    }
                }
            }

            var strays = new List<string>();
            int fromPoster = 0;
            foreach (TypeDefinitionHandle handle in reader.TypeDefinitions)
            {
                TypeDefinition type = reader.GetTypeDefinition(handle);
                string outer = OuterName(reader, type);
                if (outer == Presenter)
                    continue;
                foreach (MethodDefinitionHandle method in type.GetMethods())
                {
                    foreach (int token in CallTokens(pe, reader, method))
                    {
                        EntityHandle callee = MetadataTokens.EntityHandle(token);
                        bool posts = callee.Kind == HandleKind.MethodDefinition && posting.Contains((MethodDefinitionHandle)callee);
                        if (posts && outer == Poster)
                            fromPoster++;
                        else if (posts || IsViewPost(reader, callee))
                            strays.Add(outer + "." + reader.GetString(reader.GetMethodDefinition(method).Name));
                    }
                }
            }

            assert(posting.Count > 0, "DR2: PickupRowsHud must post its rows through the rows view's Post (no posting method found).");
            assert(strays.Count == 0 && fromPoster > 0,
                $"DR2: a drop-off row must post only from HairlineDropOffAttachment ({fromPoster} calls there); other callers: {string.Join(", ", strays)}");
        }

        // The outermost type's full name: a lambda's, iterator's or nested type's code belongs to it.
        private static string OuterName(MetadataReader reader, TypeDefinition type)
        {
            while (!type.GetDeclaringType().IsNil)
                type = reader.GetTypeDefinition(type.GetDeclaringType());
            string space = reader.GetString(type.Namespace);
            string name = reader.GetString(type.Name);
            return space.Length == 0 ? name : space + "." + name;
        }

        private static bool IsViewPost(MetadataReader reader, EntityHandle handle)
        {
            if (handle.Kind != HandleKind.MemberReference)
                return false;
            MemberReference member = reader.GetMemberReference((MemberReferenceHandle)handle);
            if (member.Parent.Kind != HandleKind.TypeReference || reader.GetString(member.Name) != "Post")
                return false;
            TypeReference parent = reader.GetTypeReference((TypeReferenceHandle)member.Parent);
            return reader.GetString(parent.Namespace) + "." + reader.GetString(parent.Name) == View;
        }

        // The method token of every call, callvirt, ldftn and ldvirtftn in a method body, walking the IL opcode by opcode.
        private static IEnumerable<int> CallTokens(PEReader pe, MetadataReader reader, MethodDefinitionHandle method)
        {
            int rva = reader.GetMethodDefinition(method).RelativeVirtualAddress;
            if (rva == 0)
                yield break;
            byte[] il = pe.GetMethodBody(rva).GetILBytes();
            int i = 0;
            while (i < il.Length)
            {
                int opcode = il[i] == 0xFE ? 256 + il[++i] : il[i];
                i++;
                if (opcode == 0x28 || opcode == 0x6F || opcode == 256 + 0x06 || opcode == 256 + 0x07)
                    yield return BitConverter.ToInt32(il, i);
                int size = VisorTopLineRows.OperandSizes[opcode];
                i += size >= 0 ? size : 4 + 4 * BitConverter.ToInt32(il, i);
            }
        }
    }
}
