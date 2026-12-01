using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

// #1560: compile unchanged production members against explicit engine boundaries. Selecting
// either gate name lets the SAME rows execute on the base tree: a rename is not a red proof.
internal static class PowerContractChecks
{
    private const string Surveillance = "src/LethalCCTV/ShipSystems/Surveillance/";
    private const string Layout = "src/Y4NGZShipSystems/ShipSystems/Layout/";
    private const string FixtureUsings = "using System; using System.Collections.Generic; " +
        "using GameNetcodeStuff; using UnityEngine; using Unity.Netcode; using Unity.Collections; " +
        "using Y4NGZCompany.Bootstrap; using Y4NGZCompany.Core.Compat; " +
        "using Y4NGZCompany.Facility.Cameras;";

    internal static int Run(string sourceRoot)
    {
        var context = new AssemblyLoadContext("CCTV power contract", isCollectible: true);
        CultureInfo previousCulture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        try
        {
            using MemoryStream image = Compile(sourceRoot);
            Assembly assembly = context.LoadFromStream(image);
            Type rows = assembly.GetType("PowerContractRows", throwOnError: true);
            int failures = 0;
            foreach (string row in new[] { "RemoteAllowedWithShipSystems", "RemoteOutageUsesElectricity", "StaleTurretProbeHearsFalse" })
            {
                failures += RunRow(row, () => rows.GetMethod(row).Invoke(null, null));
            }
            return failures;
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
            context.Unload();
        }
    }

    private static int RunRow(string name, Action run)
    {
        try
        {
            run();
            Console.WriteLine("PASS CCTV power: " + name);
            return 0;
        }
        catch (Exception ex)
        {
            Exception cause = ex is TargetInvocationException invocation ? invocation.InnerException ?? ex : ex;
            Console.Error.WriteLine("FAIL CCTV power: " + name + ": " + cause.Message);
            return 1;
        }
    }

    private static MemoryStream Compile(string root)
    {
        var trees = new List<SyntaxTree>();
        foreach (string resource in typeof(PowerContractChecks).Assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith("PowerFixture/", StringComparison.Ordinal)))
        {
            using Stream stream = typeof(PowerContractChecks).Assembly.GetManifestResourceStream(resource);
            using var reader = new StreamReader(stream);
            trees.Add(CSharpSyntaxTree.ParseText(reader.ReadToEnd(), path: resource));
        }
        foreach (string path in new[] { Surveillance + "CCTVShipSystemsBridge.cs", Surveillance + "CctvDeviceCommandPolicy.cs", Layout + "ShipSystemsApi.cs" })
            trees.Add(CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root, path)), path: path));

        AddMembers(Surveillance + "CctvDeviceCommands.cs", "CctvDeviceCommands", "Execute", "Finite", "TurretFor", "TryDescribe", "RayTarget");
        AddMembers(Surveillance + "CctvDeviceCommands.cs", "CctvDeviceCommandMessage", "IsResult", "RequestId", "TargetId", "CameraIndex", "CameraPosition");
        AddMembers(Layout + "ShipSystemsController.cs", "ShipSystemsController", "ShipPowerOnline", "BatteryBroken", "EmergencyProtocolActive",
            "CanFireTurret");
        AddMembers(Surveillance + "MonitorFocus.Context.cs", "MonitorFocus", "TryExecuteCommand", "TrySpendCommandPower", "IsDisableCommand", "IsEnableCommand", "FormatZoom");
        AddMembers(Surveillance + "MonitorFocus.State.cs", "MonitorFocus", "ContextTarget");

        string runtimeDirectory = Path.GetDirectoryName(typeof(object).Assembly.Location);
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")).Split(Path.PathSeparator)
            .Where(path => Path.GetDirectoryName(path) == runtimeDirectory)
            .Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("CctvPowerProductionFixture", trees, references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: OptimizationLevel.Release));
        var image = new MemoryStream();
        var result = compilation.Emit(image);
        if (!result.Success)
        {
            image.Dispose();
            throw new InvalidOperationException("Power fixture compile failure (NOT behavioral red proof):\n" +
                string.Join("\n", result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
        }
        image.Position = 0;
        return image;

        void AddMembers(string path, string className, params string[] names)
        {
            CompilationUnitSyntax unit = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root, path))).GetCompilationUnitRoot();
            ClassDeclarationSyntax type = unit.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == className);
            var wanted = new HashSet<string>(names, StringComparer.Ordinal);
            var selected = type.Members.Where(member => member switch
            {
                MethodDeclarationSyntax method => wanted.Contains(method.Identifier.ValueText),
                PropertyDeclarationSyntax property => wanted.Contains(property.Identifier.ValueText),
                FieldDeclarationSyntax field => field.Declaration.Variables.Any(v => wanted.Contains(v.Identifier.ValueText)),
                ClassDeclarationSyntax nested => wanted.Contains(nested.Identifier.ValueText),
                _ => false
            });
            string ns = type.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().First().Name.ToString();
            string modifiers = type.Modifiers.Any(SyntaxKind.StaticKeyword) ? "static partial" : "partial";
            string source = FixtureUsings + " namespace " + ns + " { " + modifiers + " class " + className + " {\n" +
                string.Join("\n", selected.Select(member => member.ToFullString())) + "\n} }";
            trees.Add(CSharpSyntaxTree.ParseText(source, path: path));
        }
    }
}
