using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Y4NGZCompany.Contracts.Lgu;
using Y4NGZCompany.Core.Compatibility;

namespace LategameUpgradesCompatRegression
{
    /// <summary>
    /// #802. Checks that every Lategame Upgrades member <c>LategameUpgradesCompat</c> resolves
    /// by reflection actually exists in the shipped MoreShipUpgrades.dll, with the
    /// accessibility, staticness and parameter count the shim assumes.
    ///
    /// The DLL is read as metadata only (<see cref="MetadataReader"/>), never loaded: it is a
    /// Unity assembly and loading it here would drag the whole engine in. The member table
    /// itself is compiled straight out of the product source, so this suite fails the moment
    /// the shim asks for something LGU does not have - or the moment LGU renames it.
    /// </summary>
    internal static class Program
    {
        /// <summary>Environment variable that names the DLL outright.</summary>
        private const string PathEnvironmentVariable = "LGU_DLL_PATH";

        /// <summary>Where a Gale install keeps the plugin, relative to %APPDATA%. The profile
        /// name is a wildcard: every machine spells it differently and no tracked file may
        /// carry one person's profile or user directory.</summary>
        private const string GaleRelativeDirectory =
            @"com.kesomannen.gale\lethal-company\profiles";

        private const string GaleProfileRelativeFile =
            @"BepInEx\plugins\malco-Lategame_Upgrades\MoreShipUpgrades\MoreShipUpgrades.dll";

        private static int Main(string[] args)
        {
            Console.WriteLine("LategameUpgradesCompatRegression");
            Console.WriteLine($"  Table verified against LGU {LategameUpgradesMembers.VerifiedAgainstVersion}");

            // #804. Runs whatever happens to the DLL below: these rules need no LGU at all and
            // a false completion is the failure they exist to stop.
            if (!CheckProgressRules())
                return 1;

            string path = ResolvePath(args, out string source);
            if (path == null)
            {
                Console.WriteLine();
                Console.WriteLine("SKIP: MoreShipUpgrades.dll was not found; the member table was not checked.");
                Console.WriteLine($"      Looked at: ${PathEnvironmentVariable}, a path argument, then");
                Console.WriteLine($"      %APPDATA%\\{GaleRelativeDirectory}\\*\\{GaleProfileRelativeFile}");
                Console.WriteLine("      Point it at a copy to run the check:");
                Console.WriteLine($"      {PathEnvironmentVariable}=<path> dotnet run --project tests\\LategameUpgradesCompatRegression\\LategameUpgradesCompatRegression.csproj -c Release");
                return 0;
            }

            Console.WriteLine($"  MoreShipUpgrades: {path}");
            Console.WriteLine($"  Path source: {source}");
            Console.WriteLine();

            try
            {
                return Check(path);
            }
            catch (Exception e)
            {
                Console.WriteLine($"FAIL: could not read the assembly: {e}");
                return 1;
            }
        }

        /// <summary>
        /// #804. The three rules that keep an LGU objective from closing on evidence it does not
        /// have. Every case here is a real peer state: a late joiner whose <c>currentRitual</c>
        /// is empty because it missed the RPC, a peer holding last round's <c>bombOrder</c>, and
        /// a progress trailer from the round before this one.
        /// </summary>
        private static bool CheckProgressRules()
        {
            var failures = new List<string>();

            // A count of zero is "unknown" until an RPC has executed on this peer. This is the
            // late-joiner false completion: an empty list must never read as a finished ritual.
            Expect(failures, !LguProgressRules.IsCountTrustworthy(0, observedLocally: false),
                "a polled zero must not be trusted before the list has been observed locally");
            Expect(failures, LguProgressRules.IsCountTrustworthy(0, observedLocally: true),
                "a polled zero is a completion once the list has been observed locally");
            // A positive count is self-evidencing: it can only come from a list LGU filled in.
            Expect(failures, LguProgressRules.IsCountTrustworthy(2, observedLocally: false),
                "a positive count is trustworthy on its own");
            Expect(failures, !LguProgressRules.IsCountTrustworthy(-1, observedLocally: true),
                "an unreadable member (-1) is never progress");
            Expect(failures, LguProgressRules.ObservesPopulatedList(1) && !LguProgressRules.ObservesPopulatedList(0),
                "only a populated list earns the local-observation latch");

            // LGU clears neither SerialNumber nor bombOrder between rounds.
            Expect(failures, LguProgressRules.IsStaleSerial("ABC123", "XYZ789"),
                "a serial that disagrees with this round's is last round's residue");
            Expect(failures, !LguProgressRules.IsStaleSerial("ABC123", "ABC123"),
                "this round's own serial is not stale");
            Expect(failures, !LguProgressRules.IsStaleSerial("ABC123", null)
                    && !LguProgressRules.IsStaleSerial(null, ""),
                "an unreadable serial is not evidence and must not veto the count");
            Expect(failures, LguProgressRules.IsStaleSerial(null, "ABC123"),
                "a serial polled before one was latched this round cannot be attributed to it");

            // The assignment snapshot rebroadcasts every five seconds and only ever raises.
            Expect(failures, LguProgressRules.IsTrailerForCurrentRound(42, 42, 3, 3),
                "a trailer stamped with this round applies");
            Expect(failures, !LguProgressRules.IsTrailerForCurrentRound(41, 42, 3, 3),
                "a trailer from another seed is another round");
            Expect(failures, !LguProgressRules.IsTrailerForCurrentRound(42, 42, 3, 4),
                "a trailer from another moon is another round");

            if (failures.Count == 0)
            {
                Console.WriteLine("  Progress trust rules: OK");
                return true;
            }

            Console.WriteLine();
            foreach (string failure in failures)
                Console.WriteLine($"FAIL: {failure}");
            return false;
        }

        private static void Expect(List<string> failures, bool condition, string what)
        {
            if (!condition)
                failures.Add(what);
        }

        /// <summary>
        /// The DLL to read, or null when there is none. In order: the
        /// <see cref="PathEnvironmentVariable"/> variable, the first positional argument, then
        /// every Gale profile under %APPDATA%. Arguments beginning with '-' are switches for
        /// some other runner (dotnet run passes its own through) and are never treated as
        /// paths.
        /// </summary>
        private static string ResolvePath(string[] args, out string source)
        {
            string fromEnvironment = Environment.GetEnvironmentVariable(PathEnvironmentVariable);
            if (!string.IsNullOrWhiteSpace(fromEnvironment))
            {
                source = $"${PathEnvironmentVariable}";
                return File.Exists(fromEnvironment) ? fromEnvironment : null;
            }

            foreach (string argument in args)
            {
                if (string.IsNullOrWhiteSpace(argument) || argument.StartsWith("-", StringComparison.Ordinal))
                    continue;

                source = "command-line argument";
                return File.Exists(argument) ? argument : null;
            }

            string discovered = FindInGaleProfiles();
            source = discovered == null ? null : "discovered in a Gale profile";
            return discovered;
        }

        /// <summary>Newest matching copy across the installed Gale profiles, or null. Built from
        /// %APPDATA% so no user name or profile name is written down here.</summary>
        private static string FindInGaleProfiles()
        {
            try
            {
                string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                if (string.IsNullOrEmpty(appData))
                    return null;

                string profiles = Path.Combine(appData, GaleRelativeDirectory);
                if (!Directory.Exists(profiles))
                    return null;

                string newest = null;
                DateTime newestWrite = DateTime.MinValue;
                foreach (string profile in Directory.EnumerateDirectories(profiles))
                {
                    string candidate = Path.Combine(profile, GaleProfileRelativeFile);
                    if (!File.Exists(candidate))
                        continue;

                    DateTime written = File.GetLastWriteTimeUtc(candidate);
                    if (newest != null && written <= newestWrite)
                        continue;

                    newest = candidate;
                    newestWrite = written;
                }

                return newest;
            }
            catch (Exception e)
            {
                Console.WriteLine($"  (could not scan the Gale profiles: {e.Message})");
                return null;
            }
        }

        private static int Check(string path)
        {
            using var stream = File.OpenRead(path);
            using var pe = new PEReader(stream);
            MetadataReader reader = pe.GetMetadataReader();

            AssemblyDefinition assembly = reader.GetAssemblyDefinition();
            string assemblyName = reader.GetString(assembly.Name);
            Console.WriteLine($"  Assembly: {assemblyName} {assembly.Version}");
            Console.WriteLine();

            int failures = 0;
            if (assemblyName != LategameUpgradesMembers.AssemblyName)
            {
                Console.WriteLine($"FAIL  assembly name is '{assemblyName}', expected '{LategameUpgradesMembers.AssemblyName}'");
                failures++;
            }

            var types = new Dictionary<string, TypeDefinition>(StringComparer.Ordinal);
            foreach (TypeDefinitionHandle handle in reader.TypeDefinitions)
            {
                TypeDefinition type = reader.GetTypeDefinition(handle);
                string ns = reader.GetString(type.Namespace);
                string name = reader.GetString(type.Name);
                types[string.IsNullOrEmpty(ns) ? name : ns + "." + name] = type;
            }

            foreach (LguMemberRequirement requirement in LategameUpgradesMembers.All)
            {
                string problem = Evaluate(reader, types, requirement);
                string tag = problem == null ? "PASS" : (requirement.Required ? "FAIL" : "FAIL (optional)");
                Console.WriteLine($"{tag}  {requirement.Describe()}");
                Console.WriteLine($"        used for: {requirement.UsedFor}");
                if (problem != null)
                {
                    Console.WriteLine($"        problem : {problem}");
                    failures++;
                }
            }

            Console.WriteLine();
            if (failures == 0)
            {
                Console.WriteLine($"PASS: all {LategameUpgradesMembers.All.Length} members resolve as the shim expects.");
                return 0;
            }

            Console.WriteLine($"FAIL: {failures} check(s) failed. LategameUpgradesCompat would stand down or lose a feature against this build of LGU.");
            return 1;
        }

        private static string Evaluate(
            MetadataReader reader,
            Dictionary<string, TypeDefinition> types,
            LguMemberRequirement requirement)
        {
            if (!types.TryGetValue(requirement.DeclaringType, out TypeDefinition type))
                return "type not found";

            switch (requirement.Kind)
            {
                case LguMemberKind.Type:
                    return CompareAccessibility(requirement.Accessibility, TypeAccessibility(type));

                case LguMemberKind.Field:
                    return EvaluateField(reader, type, requirement);

                case LguMemberKind.Property:
                    return EvaluateProperty(reader, type, requirement);

                case LguMemberKind.Method:
                    return EvaluateMethod(reader, type, requirement);

                default:
                    return "unknown member kind";
            }
        }

        private static string EvaluateField(MetadataReader reader, TypeDefinition type, LguMemberRequirement requirement)
        {
            foreach (FieldDefinitionHandle handle in type.GetFields())
            {
                FieldDefinition field = reader.GetFieldDefinition(handle);
                if (reader.GetString(field.Name) != requirement.Member)
                    continue;

                bool isStatic = (field.Attributes & FieldAttributes.Static) != 0;
                if (isStatic != requirement.IsStatic)
                    return $"field is {(isStatic ? "static" : "instance")}, expected {(requirement.IsStatic ? "static" : "instance")}";

                return CompareAccessibility(requirement.Accessibility, Accessibility(field.Attributes & FieldAttributes.FieldAccessMask));
            }

            return "field not found";
        }

        private static string EvaluateProperty(MetadataReader reader, TypeDefinition type, LguMemberRequirement requirement)
        {
            foreach (PropertyDefinitionHandle handle in type.GetProperties())
            {
                PropertyDefinition property = reader.GetPropertyDefinition(handle);
                if (reader.GetString(property.Name) != requirement.Member)
                    continue;

                MethodDefinitionHandle getter = property.GetAccessors().Getter;
                if (getter.IsNil)
                    return "property has no getter";

                MethodDefinition method = reader.GetMethodDefinition(getter);
                bool isStatic = (method.Attributes & MethodAttributes.Static) != 0;
                if (isStatic != requirement.IsStatic)
                    return $"getter is {(isStatic ? "static" : "instance")}, expected {(requirement.IsStatic ? "static" : "instance")}";

                return CompareAccessibility(requirement.Accessibility, Accessibility(method.Attributes & MethodAttributes.MemberAccessMask));
            }

            return "property not found";
        }

        private static string EvaluateMethod(MetadataReader reader, TypeDefinition type, LguMemberRequirement requirement)
        {
            var mismatches = new List<string>();
            foreach (MethodDefinitionHandle handle in type.GetMethods())
            {
                MethodDefinition method = reader.GetMethodDefinition(handle);
                if (reader.GetString(method.Name) != requirement.Member)
                    continue;

                bool isStatic = (method.Attributes & MethodAttributes.Static) != 0;
                if (isStatic != requirement.IsStatic)
                {
                    mismatches.Add($"overload is {(isStatic ? "static" : "instance")}, expected {(requirement.IsStatic ? "static" : "instance")}");
                    continue;
                }

                int parameterCount = ParameterCount(reader, method);
                if (requirement.ParameterCount >= 0 && parameterCount != requirement.ParameterCount)
                {
                    mismatches.Add($"overload takes {parameterCount} parameter(s), expected {requirement.ParameterCount}");
                    continue;
                }

                return CompareAccessibility(requirement.Accessibility, Accessibility(method.Attributes & MethodAttributes.MemberAccessMask));
            }

            return mismatches.Count == 0 ? "method not found" : string.Join("; ", mismatches);
        }

        /// <summary>Parameter count straight out of the method signature blob, so a compiler-
        /// generated parameter row (or the lack of one) cannot skew it.</summary>
        private static int ParameterCount(MetadataReader reader, MethodDefinition method)
        {
            BlobReader blob = reader.GetBlobReader(method.Signature);
            SignatureHeader header = blob.ReadSignatureHeader();
            if (header.IsGeneric)
                blob.ReadCompressedInteger();
            return blob.ReadCompressedInteger();
        }

        private static string CompareAccessibility(string expected, string actual)
        {
            return string.Equals(expected, actual, StringComparison.Ordinal)
                ? null
                : $"accessibility is {actual}, expected {expected}";
        }

        private static string TypeAccessibility(TypeDefinition type)
        {
            switch (type.Attributes & TypeAttributes.VisibilityMask)
            {
                case TypeAttributes.Public:
                case TypeAttributes.NestedPublic:
                    return "Public";
                case TypeAttributes.NotPublic:
                case TypeAttributes.NestedAssembly:
                    return "Assembly";
                case TypeAttributes.NestedPrivate:
                    return "Private";
                case TypeAttributes.NestedFamily:
                    return "Family";
                default:
                    return (type.Attributes & TypeAttributes.VisibilityMask).ToString();
            }
        }

        private static string Accessibility(FieldAttributes access)
        {
            switch (access)
            {
                case FieldAttributes.Public:
                    return "Public";
                case FieldAttributes.Assembly:
                    return "Assembly";
                case FieldAttributes.Private:
                    return "Private";
                case FieldAttributes.Family:
                    return "Family";
                case FieldAttributes.FamORAssem:
                    return "FamORAssem";
                case FieldAttributes.FamANDAssem:
                    return "FamANDAssem";
                default:
                    return access.ToString();
            }
        }

        private static string Accessibility(MethodAttributes access)
        {
            switch (access)
            {
                case MethodAttributes.Public:
                    return "Public";
                case MethodAttributes.Assembly:
                    return "Assembly";
                case MethodAttributes.Private:
                    return "Private";
                case MethodAttributes.Family:
                    return "Family";
                case MethodAttributes.FamORAssem:
                    return "FamORAssem";
                case MethodAttributes.FamANDAssem:
                    return "FamANDAssem";
                default:
                    return access.ToString();
            }
        }
    }
}
