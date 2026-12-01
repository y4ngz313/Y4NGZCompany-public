using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

using static TestRun;

namespace ModuleContractsRegression
{
    /// <summary>
    /// Names that other plugins and the planned Contracted splits depend on, read from the compiled
    /// Contracted and Ship Systems assemblies' metadata. A moved or re-typed member fails its own row,
    /// naming the member, so a slice that relocates code adds a row here instead of a source search.
    /// </summary>
    internal static class ContractedMemberShapeChecks
    {
        private const string MoonContractState = "Y4NGZCompany.Contracts._Shared.MoonContractState";
        private const string MoonContractRuntimePatch = "Y4NGZCompany.Contracts._Shared.MoonContractRuntimePatch";
        private const string MoonEscalationState = "Y4NGZCompany.Escalations._Shared.MoonEscalationState";
        private const string UpdateTiming = MoonEscalationState + "+UpdateTiming";
        private const string ContractsBootstrap = "Y4NGZCompany.Bootstrap.ContractsBootstrap";
        private const string PerformanceReportXpPresenter = "Y4NGZCompany.Contracts._Shared.PerformanceReportXpPresenter";
        private const string MoonContractRoundEndState = "Y4NGZCompany.Contracts._Shared.MoonContractRoundEndState";
        private const string ContractProgressionEvents = "Y4NGZCompany.Contracts._Shared.ContractProgressionEvents";
        private const string ContractProgressionEvent = "Y4NGZCompany.Contracts._Shared.ContractProgressionEvent";
        private const string ContainmentBreachDirector = "Y4NGZCompany.Contracts.ContainmentBreach.ContainmentBreachDirector";
        private const string ShipSystemsApi = "Y4NGZCompany.ShipSystems.Layout.ShipSystemsApi";
        private const string ShipSystemsController = "Y4NGZCompany.ShipSystems.Layout.ShipSystemsController";

        // Why another mod needs a row's member; its failure message ends with this.
        private const string UpgradesBinds = "Y4NGZUpgrades binds it by name";
        private const string UpgradesAndCctvBind = "Y4NGZUpgrades and LethalCCTV bind it by name";
        private const string PublishedUpgradesBinds = "published Y4NGZUpgrades 1.2.1 binds it by name";
        private const string PublishedCctvBinds = "published LethalCCTV 1.3.2 binds it by name";

        private enum MemberKind { Method, Property, Field, Constructor, Event, SoleMethod }

        // Parameters and Returns use C# keywords for primitives and full names otherwise. A Field row's
        // Returns is the field type, an Event row's Returns is the handler type, and a Constructor row's
        // Member is ".ctor". Nested types are named Outer+Nested. A Property row checks the getter and an
        // Event row the add accessor. Access is checked only where a row sets it. A member is static
        // unless the row sets Instance; a constructor is always instance. Constant is a literal field's
        // value. A SoleMethod row passes when the type has exactly one method of that name and its first
        // parameter is Parameters[0]; its Returns and later parameters are not checked. Reason says why
        // another mod needs the member.
        private readonly record struct Row(
            string TypeFullName,
            string Member,
            MemberKind Kind,
            string[] Parameters,
            string Returns,
            MethodAttributes? Access = null,
            bool Instance = false,
            int? Constant = null,
            string Reason = null);

        private static readonly Row[] ContractedRows =
        {
            new(MoonContractState, "IsNoContractLevel", MemberKind.Method, new[] { "SelectableLevel" }, "bool", Access: MethodAttributes.Public),
            new(MoonContractState, "GetCurrentContract", MemberKind.Method, Array.Empty<string>(),
                "Y4NGZCompany.Contracts._Shared.MoonContractType"),
            new(MoonContractState, "GetCurrentRiskTier", MemberKind.Method, Array.Empty<string>(), "char"),
            new(MoonContractState, "GetRiskTier", MemberKind.Method, new[] { "SelectableLevel" }, "char"),
            new(MoonContractState, "ContainmentLockdownHeld", MemberKind.Property, Array.Empty<string>(), "bool"),
            new(MoonContractState, "GetCctvObjectiveMarkers", MemberKind.Method, Array.Empty<string>(),
                "System.Collections.Generic.IReadOnlyList<Y4NGZCompany.Contracts._Shared.MoonContractObjectiveMarker>"),
            new(MoonContractState, "UpdateActiveContractMechanics", MemberKind.Method, Array.Empty<string>(), "void"),
            new(MoonContractState, "AppendMechanicsBreakdown", MemberKind.Method, new[] { "System.Text.StringBuilder", "double" }, "void"),
            new(MoonContractState, "ClearMechanicsStepTimes", MemberKind.Method, Array.Empty<string>(), "void"),
            new(MoonContractRuntimePatch, "MarkRevealFrame", MemberKind.Method, Array.Empty<string>(), "void"),
            new(MoonContractRuntimePatch, "SubStepRecorder", MemberKind.Field, Array.Empty<string>(), "System.Action<string, long, bool>"),
            new(MoonEscalationState, "UpdateRuntime", MemberKind.Method, Array.Empty<string>(), "void"),
            new(MoonEscalationState, "RollRuntimeEscalation", MemberKind.Method, Array.Empty<string>(), "void",
                Access: MethodAttributes.Private),
            new(MoonEscalationState, "RecordRuntimeStep", MemberKind.Method, new[] { "string", "long", "bool" }, "void"),
            new(MoonEscalationState, "RuntimeStepTimestamp", MemberKind.Method, Array.Empty<string>(), "long"),
            new(MoonEscalationState, "SlowPassThresholdMilliseconds", MemberKind.Field, Array.Empty<string>(), "double"),
            new(UpdateTiming, ".ctor", MemberKind.Constructor, new[] { "string" }, "void"),
            new(ContractsBootstrap, "EscalationNoneChance", MemberKind.Field, Array.Empty<string>(), "BepInEx.Configuration.ConfigEntry<float>"),
            new(ContractsBootstrap, "StrangerEscalationChance", MemberKind.Field, Array.Empty<string>(), "BepInEx.Configuration.ConfigEntry<float>"),
            new(ContractsBootstrap, "CultEscalationChance", MemberKind.Field, Array.Empty<string>(), "BepInEx.Configuration.ConfigEntry<float>"),
            new(ContractsBootstrap, "BlacksiteRetrievalChance", MemberKind.Field, Array.Empty<string>(), "BepInEx.Configuration.ConfigEntry<float>"),

            // Public members Y4NGZUpgrades binds by name.
            new(PerformanceReportXpPresenter, "ProtocolVersion", MemberKind.Field, Array.Empty<string>(), "int",
                Access: MethodAttributes.Public, Constant: 1, Reason: UpgradesBinds),
            new(PerformanceReportXpPresenter, "IsReportWritePending", MemberKind.Method, Array.Empty<string>(), "bool",
                Access: MethodAttributes.Public, Reason: UpgradesBinds),
            new(PerformanceReportXpPresenter, "IsReportApplied", MemberKind.Method, Array.Empty<string>(), "bool",
                Access: MethodAttributes.Public, Reason: UpgradesBinds),
            new(PerformanceReportXpPresenter, "TryApplyNotes", MemberKind.Method, new[] { "object", "int" }, "bool",
                Access: MethodAttributes.Public, Reason: UpgradesBinds),
            new(ContractProgressionEvents, "Published", MemberKind.Event, Array.Empty<string>(),
                "System.Action<" + ContractProgressionEvent + ">", Access: MethodAttributes.Public, Reason: UpgradesBinds),
            new(ContractProgressionEvents, "CurrentSchemaVersion", MemberKind.Field, Array.Empty<string>(), "int",
                Access: MethodAttributes.Public, Constant: 1, Reason: UpgradesBinds),
            EventGetter("SchemaVersion", "int"),
            EventGetter("EventId", "string"),
            EventGetter("Kind", "Y4NGZCompany.Contracts._Shared.ContractProgressionEventKind"),
            EventGetter("PlayerClientId", "ulong"),
            EventGetter("ContractId", "string"),
            EventGetter("ContractType", "string"),
            EventGetter("SourceLabel", "string"),
            EventGetter("Count", "int"),
            EventGetter("Seconds", "float"),
            EventGetter("ContractSucceeded", "bool"),
            EventGetter("CrewWide", "bool"),

            // Non-public members published Y4NGZUpgrades 1.2.1 binds by name.
            new(MoonContractRoundEndState, "_hasPending", MemberKind.Field, Array.Empty<string>(), "bool",
                Access: MethodAttributes.Private, Reason: PublishedUpgradesBinds),
            new(MoonContractRoundEndState, "_performanceReportApplyCoroutine", MemberKind.Field, Array.Empty<string>(),
                "UnityEngine.Coroutine", Access: MethodAttributes.Private, Reason: PublishedUpgradesBinds),
            new(ContractProgressionEvents, "Publish", MemberKind.SoleMethod, new[] { ContractProgressionEvent }, null,
                Reason: PublishedUpgradesBinds),

            // The five lockdown-gate forwards published LethalCCTV 1.3.2 binds by name (static, no parameters).
            new(ContainmentBreachDirector, "LockdownActive", MemberKind.Property, Array.Empty<string>(), "bool", Reason: PublishedCctvBinds),
            new(ContainmentBreachDirector, "PrepareLockdownGates", MemberKind.Method, Array.Empty<string>(), "void", Reason: PublishedCctvBinds),
            new(ContainmentBreachDirector, "BeginLockdown", MemberKind.Method, Array.Empty<string>(), "void", Reason: PublishedCctvBinds),
            new(ContainmentBreachDirector, "PlayLockdownSlam", MemberKind.Method, Array.Empty<string>(), "void", Reason: PublishedCctvBinds),
            new(ContainmentBreachDirector, "EndLockdown", MemberKind.Method, Array.Empty<string>(), "void", Reason: PublishedCctvBinds),
        };

        private static readonly Row[] ShipSystemsRows =
        {
            new(ShipSystemsApi, "ProtocolVersion", MemberKind.Field, Array.Empty<string>(), "int",
                Access: MethodAttributes.Public, Constant: 1, Reason: UpgradesBinds),
            new(ShipSystemsApi, "IsBatteryBroken", MemberKind.Method, Array.Empty<string>(), "bool",
                Access: MethodAttributes.Public, Reason: UpgradesAndCctvBind),
            new(ShipSystemsApi, "IsShipPowerOnline", MemberKind.Method, Array.Empty<string>(), "bool",
                Access: MethodAttributes.Public, Reason: UpgradesAndCctvBind),

            // Non-public members published Y4NGZUpgrades 1.2.1 binds by name. Its Harmony patches find the
            // three methods at any access, so their access is not pinned: today RestoreBatteryPower is
            // private, BreakBattery internal and ApplyPlayerBatteryHit private.
            new(ShipSystemsController, "_batteryBroken", MemberKind.Field, Array.Empty<string>(), "bool",
                Access: MethodAttributes.Private, Instance: true, Reason: PublishedUpgradesBinds),
            new(ShipSystemsController, "_shipPowerOnline", MemberKind.Field, Array.Empty<string>(), "bool",
                Access: MethodAttributes.Private, Instance: true, Reason: PublishedUpgradesBinds),
            new(ShipSystemsController, "RestoreBatteryPower", MemberKind.Method, new[] { "bool", "GameNetcodeStuff.PlayerControllerB" },
                "void", Instance: true, Reason: PublishedUpgradesBinds),
            new(ShipSystemsController, "BreakBattery", MemberKind.Method, new[] { "string" }, "void",
                Instance: true, Reason: PublishedUpgradesBinds),
            new(ShipSystemsController, "ApplyPlayerBatteryHit", MemberKind.Method,
                new[] { "int", "UnityEngine.Vector3", "GameNetcodeStuff.PlayerControllerB", "bool" }, "bool",
                Instance: true, Reason: PublishedUpgradesBinds),
        };

        // A public instance getter of the progression event, which Y4NGZUpgrades reads by name.
        private static Row EventGetter(string name, string type) =>
            new(ContractProgressionEvent, name, MemberKind.Property, Array.Empty<string>(), type,
                Access: MethodAttributes.Public, Instance: true, Reason: UpgradesBinds);

        internal static void CheckMemberShapes(string contractedPath, string shipSystemsPath)
        {
            CheckRows("Y4NGZCompany", "first", contractedPath, ContractedRows);
            CheckRows("Y4NGZShipSystems", "second", shipSystemsPath, ShipSystemsRows);
        }

        private static void CheckRows(string assembly, string argument, string path, Row[] rows)
        {
            if (!File.Exists(path))
            {
                Fail("Build " + assembly + " in Debug before this suite, or pass its DLL path as the " + argument + " argument: " + path);
                return;
            }

            using var stream = File.OpenRead(path);
            using var pe = new PEReader(stream);
            MetadataReader reader = pe.GetMetadataReader();
            var decoder = new ShapeTypeProvider();

            foreach (Row row in rows)
            {
                string label = row.TypeFullName + "." + row.Member;
                string reason = row.Reason is null ? string.Empty : "; " + row.Reason;
                if (!TryFindType(reader, row.TypeFullName, out TypeDefinition type))
                {
                    Fail(label + ": type " + row.TypeFullName + " is missing from " + path + reason);
                    continue;
                }

                string expected = Describe(row);
                List<string> found = new();
                bool matched = false;
                foreach ((string actual, MethodAttributes access) in Candidates(reader, type, row, decoder))
                {
                    found.Add(actual + " [" + access + "]");
                    matched |= actual == expected && (row.Access is null || access == row.Access);
                }

                bool sole = row.Kind == MemberKind.SoleMethod;
                matched &= !sole || found.Count == 1;
                Assert(matched, label + ": expected " + (sole ? "exactly one " : string.Empty)
                    + (row.Access is null ? string.Empty : row.Access.ToString().ToLowerInvariant() + " ")
                    + expected + " but " + (found.Count == 0 ? "the type has no " + Noun(row.Kind) + " of that name" : "found " + string.Join("; ", found))
                    + reason);
            }
        }

        private static string Noun(MemberKind kind) => kind switch
        {
            MemberKind.Property => "property with a getter",
            MemberKind.Field => "field",
            MemberKind.Constructor => "constructor",
            MemberKind.Event => "event with an add accessor",
            _ => "method",
        };

        private static string Describe(Row row)
        {
            string scope = row.Instance || row.Kind == MemberKind.Constructor ? "instance " : "static ";
            return row.Kind switch
            {
                MemberKind.Field => scope + row.Returns + " " + row.Member
                    + (row.Constant is int value ? " = " + value.ToString(CultureInfo.InvariantCulture) : string.Empty),
                MemberKind.Event => scope + "event " + row.Returns + " " + row.Member,
                MemberKind.SoleMethod => scope + row.Member + "(" + row.Parameters[0] + ", ...)",
                _ => scope + row.Returns + " " + (row.Kind == MemberKind.Property ? "get_" : string.Empty) + row.Member
                    + "(" + string.Join(", ", row.Parameters) + ")",
            };
        }

        private static string Describe(MetadataReader reader, MethodDefinition method, ShapeTypeProvider decoder)
        {
            MethodSignature<string> signature = method.DecodeSignature(decoder, null);
            return (signature.Header.IsInstance ? "instance " : "static ") + signature.ReturnType + " "
                + reader.GetString(method.Name) + "(" + string.Join(", ", signature.ParameterTypes) + ")";
        }

        // A SoleMethod row's shape: the first parameter only, whatever follows it.
        private static string DescribeFirstParameter(MetadataReader reader, MethodDefinition method, ShapeTypeProvider decoder)
        {
            MethodSignature<string> signature = method.DecodeSignature(decoder, null);
            return (signature.Header.IsInstance ? "instance " : "static ") + reader.GetString(method.Name)
                + "(" + (signature.ParameterTypes.Length == 0 ? string.Empty : signature.ParameterTypes[0] + ", ...") + ")";
        }

        // " = <value>" for a literal int field, the constant's type code for another literal, and
        // " (not a constant)" for a field that is not one.
        private static string ConstantSuffix(MetadataReader reader, FieldDefinition field)
        {
            ConstantHandle handle = field.GetDefaultValue();
            if ((field.Attributes & FieldAttributes.Literal) == 0 || handle.IsNil)
                return " (not a constant)";

            Constant constant = reader.GetConstant(handle);
            return " = " + (constant.TypeCode == ConstantTypeCode.Int32
                ? reader.GetBlobReader(constant.Value).ReadInt32().ToString(CultureInfo.InvariantCulture)
                : constant.TypeCode.ToString());
        }

        // An event's handler type, which metadata holds as a definition, a reference or a generic instance.
        private static string HandlerType(MetadataReader reader, EntityHandle handle, ShapeTypeProvider decoder) => handle.Kind switch
        {
            HandleKind.TypeDefinition => decoder.GetTypeFromDefinition(reader, (TypeDefinitionHandle)handle, 0),
            HandleKind.TypeReference => decoder.GetTypeFromReference(reader, (TypeReferenceHandle)handle, 0),
            _ => decoder.GetTypeFromSpecification(reader, null, (TypeSpecificationHandle)handle, 0),
        };

        private static bool TryFindType(MetadataReader reader, string fullName, out TypeDefinition result)
        {
            foreach (TypeDefinitionHandle handle in reader.TypeDefinitions)
            {
                TypeDefinition type = reader.GetTypeDefinition(handle);
                if (TypeName(reader, type) == fullName)
                {
                    result = type;
                    return true;
                }
            }

            result = default;
            return false;
        }

        // Namespace.Name for a top-level type, DeclaringTypeName+Name for a nested one.
        private static string TypeName(MetadataReader reader, TypeDefinition type)
        {
            string name = reader.GetString(type.Name);
            TypeDefinitionHandle declaring = type.GetDeclaringType();
            if (!declaring.IsNil)
                return TypeName(reader, reader.GetTypeDefinition(declaring)) + "+" + name;

            string ns = reader.GetString(type.Namespace);
            return (ns.Length == 0 ? string.Empty : ns + ".") + name;
        }

        // A method or constructor row's overloads, a SoleMethod row's methods of that name, a property
        // row's getter, an event row's add accessor, or a field row's fields. Field and method access
        // share one encoding (ECMA-335 II.23.1.5 and II.23.1.10), so a field's access is given as the
        // MethodAttributes of the same value.
        private static IEnumerable<(string Shape, MethodAttributes Access)> Candidates(
            MetadataReader reader, TypeDefinition type, Row row, ShapeTypeProvider decoder)
        {
            if (row.Kind == MemberKind.Field)
            {
                foreach (FieldDefinitionHandle handle in type.GetFields())
                {
                    FieldDefinition field = reader.GetFieldDefinition(handle);
                    if (reader.GetString(field.Name) == row.Member)
                        yield return (((field.Attributes & FieldAttributes.Static) != 0 ? "static " : "instance ")
                            + field.DecodeSignature(decoder, null) + " " + row.Member
                            + (row.Constant is null ? string.Empty : ConstantSuffix(reader, field)),
                            (MethodAttributes)(int)(field.Attributes & FieldAttributes.FieldAccessMask));
                }

                yield break;
            }

            if (row.Kind == MemberKind.Property)
            {
                foreach (PropertyDefinitionHandle handle in type.GetProperties())
                {
                    PropertyDefinition property = reader.GetPropertyDefinition(handle);
                    if (reader.GetString(property.Name) == row.Member && !property.GetAccessors().Getter.IsNil)
                    {
                        MethodDefinition getter = reader.GetMethodDefinition(property.GetAccessors().Getter);
                        yield return (Describe(reader, getter, decoder), getter.Attributes & MethodAttributes.MemberAccessMask);
                    }
                }

                yield break;
            }

            if (row.Kind == MemberKind.Event)
            {
                foreach (EventDefinitionHandle handle in type.GetEvents())
                {
                    EventDefinition definition = reader.GetEventDefinition(handle);
                    if (reader.GetString(definition.Name) == row.Member && !definition.GetAccessors().Adder.IsNil)
                    {
                        MethodAttributes adder = reader.GetMethodDefinition(definition.GetAccessors().Adder).Attributes;
                        yield return (((adder & MethodAttributes.Static) != 0 ? "static " : "instance ") + "event "
                            + HandlerType(reader, definition.Type, decoder) + " " + row.Member,
                            adder & MethodAttributes.MemberAccessMask);
                    }
                }

                yield break;
            }

            foreach (MethodDefinitionHandle handle in type.GetMethods())
            {
                MethodDefinition method = reader.GetMethodDefinition(handle);
                if (reader.GetString(method.Name) == row.Member)
                    yield return (row.Kind == MemberKind.SoleMethod ? DescribeFirstParameter(reader, method, decoder) : Describe(reader, method, decoder),
                        method.Attributes & MethodAttributes.MemberAccessMask);
            }
        }

        // Decodes signature types to the strings the rows use.
        private sealed class ShapeTypeProvider : ISignatureTypeProvider<string, object>
        {
            public string GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode switch
            {
                PrimitiveTypeCode.Boolean => "bool",
                PrimitiveTypeCode.Char => "char",
                PrimitiveTypeCode.Void => "void",
                PrimitiveTypeCode.Int32 => "int",
                PrimitiveTypeCode.Int64 => "long",
                PrimitiveTypeCode.UInt64 => "ulong",
                PrimitiveTypeCode.Double => "double",
                PrimitiveTypeCode.Single => "float",
                PrimitiveTypeCode.String => "string",
                PrimitiveTypeCode.Object => "object",
                _ => typeCode.ToString(),
            };

            public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind)
            {
                TypeDefinition type = reader.GetTypeDefinition(handle);
                return FullName(reader.GetString(type.Namespace), reader.GetString(type.Name));
            }

            public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind)
            {
                TypeReference type = reader.GetTypeReference(handle);
                return FullName(reader.GetString(type.Namespace), reader.GetString(type.Name));
            }

            public string GetTypeFromSpecification(MetadataReader reader, object context, TypeSpecificationHandle handle, byte rawTypeKind) =>
                reader.GetTypeSpecification(handle).DecodeSignature(this, context);

            public string GetGenericInstantiation(string genericType, ImmutableArray<string> typeArguments) =>
                genericType + "<" + string.Join(", ", typeArguments) + ">";

            public string GetArrayType(string elementType, ArrayShape shape) => elementType + "[" + new string(',', shape.Rank - 1) + "]";
            public string GetSZArrayType(string elementType) => elementType + "[]";
            public string GetByReferenceType(string elementType) => "ref " + elementType;
            public string GetPointerType(string elementType) => elementType + "*";
            public string GetPinnedType(string elementType) => elementType;
            public string GetModifiedType(string modifier, string unmodifiedType, bool isRequired) => unmodifiedType;
            public string GetFunctionPointerType(MethodSignature<string> signature) => "fnptr";
            public string GetGenericMethodParameter(object context, int index) => "!!" + index;
            public string GetGenericTypeParameter(object context, int index) => "!" + index;

            private static string FullName(string ns, string name)
            {
                int arity = name.IndexOf('`');
                if (arity >= 0)
                    name = name.Substring(0, arity);
                return ns.Length == 0 ? name : ns + "." + name;
            }
        }
    }
}
