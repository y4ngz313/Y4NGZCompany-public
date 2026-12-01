using System;
using System.IO;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Y4NGZCompany.Tests.ShipTurretRegression
{
    // #1560 S7 R27 and D4 R4: the public turret APIs in the built assembly.
    internal static class ApiShapeChecks
    {
        internal static void ApiExposesPitchLimitsAndPerGunYawLimit()
        {
            string dllPath = Path.Combine(RepoRoot.Find(), "src", "Y4NGZShipSystems", "bin", "Debug", "Y4NGZShipSystems.dll");
            Check.That(File.Exists(dllPath), "the built Y4NGZShipSystems.dll is missing at " + dllPath + " (build src/Y4NGZShipSystems first)");

            using FileStream stream = File.OpenRead(dllPath);
            using var pe = new PEReader(stream);
            MetadataReader reader = pe.GetMetadataReader();

            TypeDefinition api = default;
            bool found = false;
            foreach (TypeDefinitionHandle handle in reader.TypeDefinitions)
            {
                TypeDefinition type = reader.GetTypeDefinition(handle);
                if (reader.GetString(type.Namespace) == "Y4NGZCompany.ShipSystems.Turret" && reader.GetString(type.Name) == "ShipTurretApi")
                {
                    api = type;
                    found = true;
                    break;
                }
            }

            Check.That(found, "type Y4NGZCompany.ShipSystems.Turret.ShipTurretApi is missing from " + dllPath);

            foreach (string name in new[] { "PitchMinDeg", "PitchMaxDeg" })
                Check.That(IsPublicStaticFloat(reader, api, name), "ShipTurretApi must have a public static float property " + name);

            // #1760 W14-D: each wall gun has its own yaw limit, published as a method taking the gun; the roof turret's
            // aim-limit members stay gone.
            Check.That(HasMember(reader, api.GetMethods(), h => reader.GetMethodDefinition(h).Name, "YawLimitDeg")
                && !HasMember(reader, api.GetProperties(), h => reader.GetPropertyDefinition(h).Name, "YawLimitDeg"),
                "ShipTurretApi must publish YawLimitDeg as a per-gun method, not a property");
            foreach (string old in new[] { "AimLimits", "AimPitchMin" })
            {
                Check.That(!HasMember(reader, api.GetProperties(), h => reader.GetPropertyDefinition(h).Name, old)
                    && !HasMember(reader, api.GetMethods(), h => reader.GetMethodDefinition(h).Name, "get_" + old),
                    "ShipTurretApi must no longer have the member " + old);
            }
        }

        internal static void ShipTurretDebugApiMatchesDebugTools()
        {
            string dllPath = Path.Combine(RepoRoot.Find(), "src", "Y4NGZShipSystems", "bin", "Debug", "Y4NGZShipSystems.dll");
            Check.That(File.Exists(dllPath), "the built Y4NGZShipSystems.dll is missing at " + dllPath + " (build src/Y4NGZShipSystems first)");

            using FileStream stream = File.OpenRead(dllPath);
            using var pe = new PEReader(stream);
            MetadataReader reader = pe.GetMetadataReader();
            TypeDefinition api = default;
            bool found = false;
            foreach (TypeDefinitionHandle handle in reader.TypeDefinitions)
            {
                TypeDefinition type = reader.GetTypeDefinition(handle);
                if (reader.GetString(type.Namespace) == "Y4NGZCompany.ShipSystems.Surveillance"
                    && reader.GetString(type.Name) == "ShipTurretDebugApi")
                {
                    api = type;
                    found = true;
                    break;
                }
            }

            Check.That(found, "type Y4NGZCompany.ShipSystems.Surveillance.ShipTurretDebugApi is missing from " + dllPath);
            Check.That((api.Attributes & TypeAttributes.VisibilityMask) == TypeAttributes.Public
                && (api.Attributes & (TypeAttributes.Abstract | TypeAttributes.Sealed)) == (TypeAttributes.Abstract | TypeAttributes.Sealed),
                "ShipTurretDebugApi must be a public static class");

            int startCount = 0, showCount = 0, clearCount = 0, statusCount = 0;
            bool startWithoutLayout = false, startWithLayout = false;
            foreach (MethodDefinitionHandle handle in api.GetMethods())
            {
                MethodDefinition method = reader.GetMethodDefinition(handle);
                if ((method.Attributes & MethodAttributes.MemberAccessMask) != MethodAttributes.Public
                    || (method.Attributes & MethodAttributes.Static) == 0)
                    continue;

                switch (reader.GetString(method.Name))
                {
                    case "StartPlacement":
                        startCount++;
                        startWithoutLayout |= MatchesDebugSignature(reader, method, SignatureTypeCode.Void, false);
                        startWithLayout |= MatchesDebugSignature(reader, method, SignatureTypeCode.Void, true);
                        break;
                    case "ShowPreview":
                        showCount++;
                        Check.That(MatchesDebugSignature(reader, method, SignatureTypeCode.Void, false),
                            "ShowPreview must return void and take no arguments");
                        break;
                    case "ClearPreview":
                        clearCount++;
                        Check.That(MatchesDebugSignature(reader, method, SignatureTypeCode.Void, false),
                            "ClearPreview must return void and take no arguments");
                        break;
                    case "GetStatus":
                        statusCount++;
                        Check.That(MatchesDebugSignature(reader, method, SignatureTypeCode.String, false),
                            "GetStatus must return string and take no arguments");
                        break;
                }
            }

            Check.That(startCount == 2 && startWithoutLayout && startWithLayout,
                "StartPlacement must have exactly two public static void overloads: () and (string)");
            Check.Equal(1, showCount, "ShowPreview must have exactly one public static overload for Debug Tools' name-only lookup");
            Check.Equal(1, clearCount, "ClearPreview must have exactly one public static overload for Debug Tools' name-only lookup");
            Check.Equal(1, statusCount, "GetStatus must have exactly one public static overload for Debug Tools' name-only lookup");
        }

        private static bool MatchesDebugSignature(MetadataReader reader, MethodDefinition method, SignatureTypeCode returnType, bool takesString)
        {
            BlobReader signature = reader.GetBlobReader(method.Signature);
            SignatureHeader header = signature.ReadSignatureHeader();
            if (header.IsInstance || header.IsGeneric || header.CallingConvention != SignatureCallingConvention.Default)
                return false;

            return signature.ReadCompressedInteger() == (takesString ? 1 : 0)
                && signature.ReadSignatureTypeCode() == returnType
                && (!takesString || signature.ReadSignatureTypeCode() == SignatureTypeCode.String)
                && signature.RemainingBytes == 0;
        }

        private static bool HasMember<T>(MetadataReader reader, System.Collections.Generic.IEnumerable<T> handles, Func<T, StringHandle> nameOf, string name)
        {
            foreach (T handle in handles)
                if (reader.GetString(nameOf(handle)) == name)
                    return true;
            return false;
        }

        private static bool IsPublicStaticFloat(MetadataReader reader, TypeDefinition type, string name)
        {
            foreach (PropertyDefinitionHandle handle in type.GetProperties())
            {
                PropertyDefinition property = reader.GetPropertyDefinition(handle);
                if (reader.GetString(property.Name) != name)
                    continue;

                MethodDefinitionHandle getterHandle = property.GetAccessors().Getter;
                if (getterHandle.IsNil)
                    return false;

                MethodDefinition getter = reader.GetMethodDefinition(getterHandle);
                if ((getter.Attributes & MethodAttributes.MemberAccessMask) != MethodAttributes.Public
                    || (getter.Attributes & MethodAttributes.Static) == 0)
                    return false;

                BlobReader signature = reader.GetBlobReader(getter.Signature);
                SignatureHeader header = signature.ReadSignatureHeader();
                if (header.IsGeneric)
                    signature.ReadCompressedInteger();
                signature.ReadCompressedInteger();
                return signature.ReadSignatureTypeCode() == SignatureTypeCode.Single;
            }

            return false;
        }
    }
}
