using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCompany.Core.Compatibility;

// #1219 H2. Shared by TerminalCompatibilityRegression and MoonsPlusCompatibilityRegression.
//
// Interactive Terminal API 1.3.3 and Lategame Upgrades 3.14.1 as the 'contracts' takeover
// sees them, emitted into their own dynamic assemblies so an absent or reshaped install is a
// real one: the type is missing from the AppDomain, or the member really has another shape.
// Names and signatures match the installed DLLs (ilspycmd over the Test 3 profile):
// InteractiveTerminalManager.registeredApplications/commandSensitive (internal static
// dictionaries), public static ContainsApplication(string), the RegisterApplication<T>
// factory closure '<>c__14`1'<T>.'<RegisterApplication>b__14_0' (Activator.CreateInstance<T>),
// and TerminalPatcher.CustomParser(ref Terminal __instance, ref TerminalNode __result), a
// private static void Harmony postfix on Terminal.ParsePlayerSentence. The postfix is attached
// with real Harmony, so the production prefix on it is a real patch of a patch. Only
// CustomParser's Unity half (spawning the InteractiveTerminal GameObject and running the
// application) is replaced by a record of the application ITAPI would have opened.
internal enum ItapiShape
{
    /// <summary>ITAPI and LGU as installed: LGU registers 'contracts' and 'contract'.</summary>
    Supported,
    /// <summary>ITAPI only: LGU's ContractApplication type does not exist.</summary>
    LguAbsent,
    /// <summary>Neither assembly is loaded.</summary>
    ItapiAbsent,
    /// <summary>InteractiveTerminalManager keeps its registry under another field name.</summary>
    RegistryRenamed,
    /// <summary>'contracts' is registered with a plain static factory, no RegisterApplication&lt;T&gt; closure.</summary>
    NonGenericFactory,
    /// <summary>CustomParser takes Terminal and TerminalNode by value.</summary>
    ParserReshaped,
    /// <summary>CustomParser exists but ITAPI never attached it to ParsePlayerSentence.</summary>
    PostfixMissing,
}

internal readonly struct OpenedApplication
{
    internal OpenedApplication(string command, string application)
    {
        Command = command;
        Application = application;
    }

    internal string Command { get; }
    internal string Application { get; }
}

internal static class LguTerminalFixture
{
    internal const string ContractApplicationName = "MoreShipUpgrades.UI.Application.ContractApplication";
    internal const string ForeignApplicationName = "OtherTerminalMod.ContractsBoard";
    private const string ManagerName = "InteractiveTerminalAPI.UI.InteractiveTerminalManager";
    private const string PatcherName = "InteractiveTerminalAPI.Patches.TerminalComponents.TerminalPatcher";
    private const string LambdaName = "<RegisterApplication>b__14_0";

    /// <summary>What ITAPI's parser postfix did on the last typed command.</summary>
    internal static readonly List<OpenedApplication> Opened = new List<OpenedApplication>();

    /// <summary>ITAPI replaces the parse result with the vanilla help node when it opens an app.</summary>
    internal static readonly TerminalNode HelpNode = new TerminalNode();

    internal static Type ContractApplication { get; private set; }
    internal static Type ForeignApplication { get; private set; }

    private static readonly MethodInfo ParseMethod =
        typeof(Terminal).GetMethod("ParsePlayerSentence", BindingFlags.Instance | BindingFlags.NonPublic);

    private static IDictionary _applications;
    private static IDictionary _sensitive;
    private static Type _factoryType;
    private static Type _closure;

    /// <summary>Emits the requested install and, as ITAPI's own <c>PatchAll</c> does, attaches
    /// CustomParser as a postfix on ParsePlayerSentence. Call before the takeover's Apply,
    /// the order BepInEx preserves for the optional ITAPI soft dependency when present.</summary>
    internal static void Install(ItapiShape shape)
    {
        if (shape == ItapiShape.ItapiAbsent)
            return;

        AssemblyBuilder itapi = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("InteractiveTerminalAPI"), AssemblyBuilderAccess.Run);
        ModuleBuilder module = itapi.DefineDynamicModule("InteractiveTerminalAPI");

        TypeBuilder applicationBuilder = module.DefineType("InteractiveTerminalAPI.UI.Application.TerminalApplication",
            TypeAttributes.Public | TypeAttributes.Class | TypeAttributes.Abstract);
        applicationBuilder.DefineDefaultConstructor(MethodAttributes.Public);
        Type application = applicationBuilder.CreateType();
        _factoryType = typeof(Func<>).MakeGenericType(application);
        Type registryType = typeof(Dictionary<,>).MakeGenericType(typeof(string), _factoryType);

        TypeBuilder manager = module.DefineType(ManagerName, TypeAttributes.Public | TypeAttributes.Class);
        manager.DefineDefaultConstructor(MethodAttributes.Public);
        string registryField = shape == ItapiShape.RegistryRenamed ? "applications" : "registeredApplications";
        manager.DefineField(registryField, registryType, FieldAttributes.Assembly | FieldAttributes.Static);
        manager.DefineField("commandSensitive", typeof(Dictionary<string, bool>), FieldAttributes.Assembly | FieldAttributes.Static);
        MethodBuilder contains = manager.DefineMethod("ContainsApplication", MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig,
            typeof(bool), new[] { typeof(string) });
        ILGenerator il = contains.GetILGenerator();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Call, typeof(LguTerminalFixtureCallbacks).GetMethod(nameof(LguTerminalFixtureCallbacks.ContainsApplication)));
        il.Emit(OpCodes.Ret);

        TypeBuilder closure = manager.DefineNestedType("<>c__14`1", TypeAttributes.NestedPrivate | TypeAttributes.Class | TypeAttributes.Sealed);
        GenericTypeParameterBuilder t = closure.DefineGenericParameters("T")[0];
        closure.DefineDefaultConstructor(MethodAttributes.Public);
        MethodBuilder lambda = closure.DefineMethod(LambdaName, MethodAttributes.Assembly | MethodAttributes.HideBySig, application, Type.EmptyTypes);
        MethodInfo createInstance = typeof(Activator).GetMethods()
            .Single(method => method.Name == nameof(Activator.CreateInstance) && method.IsGenericMethodDefinition && method.GetParameters().Length == 0);
        il = lambda.GetILGenerator();
        il.Emit(OpCodes.Call, createInstance.MakeGenericMethod(t));
        il.Emit(OpCodes.Box, t);
        il.Emit(OpCodes.Ret);

        TypeBuilder patcher = module.DefineType(PatcherName, TypeAttributes.NotPublic | TypeAttributes.Class | TypeAttributes.Abstract | TypeAttributes.Sealed);
        bool byRef = shape != ItapiShape.ParserReshaped;
        MethodBuilder parser = patcher.DefineMethod("CustomParser", MethodAttributes.Private | MethodAttributes.Static | MethodAttributes.HideBySig, typeof(void),
            byRef ? new[] { typeof(Terminal).MakeByRefType(), typeof(TerminalNode).MakeByRefType() } : new[] { typeof(Terminal), typeof(TerminalNode) });
        parser.DefineParameter(1, ParameterAttributes.None, "__instance");
        parser.DefineParameter(2, ParameterAttributes.None, "__result");
        // The installed CustomParser is 129 bytes of IL with Unity calls, never an inlining
        // candidate; this 7-byte stand-in would be, and an inlined call site in the patched
        // ParsePlayerSentence would bypass the prefix under test.
        parser.SetImplementationFlags(MethodImplAttributes.NoInlining);
        il = parser.GetILGenerator();
        if (byRef)
        {
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ldarg_1);
        }
        else
        {
            il.Emit(OpCodes.Ldarga_S, (byte)0);
            il.Emit(OpCodes.Ldarga_S, (byte)1);
        }
        il.Emit(OpCodes.Call, typeof(LguTerminalFixtureCallbacks).GetMethod(nameof(LguTerminalFixtureCallbacks.CustomParser)));
        il.Emit(OpCodes.Ret);

        Type managerType = manager.CreateType();
        _closure = closure.CreateType();
        Type patcherType = patcher.CreateType();

        _applications = (IDictionary)Activator.CreateInstance(registryType);
        _sensitive = new Dictionary<string, bool>();
        managerType.GetField(registryField, BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, _applications);
        managerType.GetField("commandSensitive", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, _sensitive);

        ForeignApplication = EmitApplication("OtherTerminalMod", ForeignApplicationName, application);
        if (shape != ItapiShape.LguAbsent)
        {
            ContractApplication = EmitApplication("MoreShipUpgrades", ContractApplicationName, application);
            // LGU 3.14.1 Plugin.Awake: RegisterApplication<ContractApplication>(new[] { "contracts", "contract" }, false).
            if (shape == ItapiShape.NonGenericFactory)
            {
                _applications.Add(MoonContractLguTerminalTakeover.Word, StaticFactory(ContractApplication, application));
                _sensitive.Add(MoonContractLguTerminalTakeover.Word, false);
            }
            else
                Register(MoonContractLguTerminalTakeover.Word, ContractApplication);
            Register("contract", ContractApplication);
        }

        if (shape != ItapiShape.PostfixMissing)
        {
            MethodInfo customParser = patcherType.GetMethod("CustomParser", BindingFlags.Static | BindingFlags.NonPublic);
            new Harmony("WhiteSpike.InteractiveTerminalAPI").Patch(ParseMethod, postfix: new HarmonyMethod(customParser));
        }
    }

    /// <summary>ITAPI 1.3.3 <c>RegisterApplication&lt;T&gt;(command, caseSensitive)</c>: the
    /// closure factory under the exact key, and the lower-cased key in commandSensitive.</summary>
    internal static void Register(string command, Type applicationType, bool caseSensitive = false)
    {
        Type closed = _closure.MakeGenericType(applicationType);
        Delegate factory = Delegate.CreateDelegate(_factoryType, Activator.CreateInstance(closed),
            closed.GetMethod(LambdaName, BindingFlags.Instance | BindingFlags.NonPublic));
        _applications.Add(command, factory);
        _sensitive.Add(command.ToLower(), caseSensitive);
    }

    /// <summary>Test isolation only; ITAPI itself never unregisters.</summary>
    internal static void Unregister(string command)
    {
        _applications.Remove(command);
        _sensitive.Remove(command.ToLower());
    }

    /// <summary>Types <paramref name="typed"/> at the prompt and submits it through the
    /// Harmony-patched ParsePlayerSentence, as <c>Terminal.OnSubmit</c> does.</summary>
    internal static TerminalNode Submit(Terminal terminal, string typed)
    {
        terminal.screenText.text = "\n\nWelcome to the FORTUNE-9 OS\n\n>" + typed;
        terminal.textAdded = typed.Length;
        Opened.Clear();
        try
        {
            return (TerminalNode)ParseMethod.Invoke(terminal, null);
        }
        catch (TargetInvocationException e)
        {
            throw new InvalidOperationException($"Parsing '{typed}' threw: {e.InnerException}");
        }
    }

    /// <summary>ITAPI 1.3.3 <c>ContainsApplication</c>: exact key, unless the command was
    /// registered with a case flag, then any key equal ignoring case.</summary>
    internal static bool ContainsApplication(string command)
    {
        if (!_sensitive.Contains(command.ToLower()))
            return _applications.Contains(command);
        return _applications.Keys.Cast<string>().Any(key => string.Equals(key, command, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>ITAPI 1.3.3 CustomParser up to the Unity work: the untrimmed typed suffix, the
    /// registry test, then <c>Initialize(command)</c>'s factory choice and <c>func()</c>, and the
    /// help node as the parse result.</summary>
    internal static void CustomParser(ref Terminal __instance, ref TerminalNode __result)
    {
        string text = __instance.screenText.text;
        string command = text.Substring(text.Length - __instance.textAdded);
        if (!ContainsApplication(command))
            return;

        object factory = _applications.Contains(command) ? _applications[command] : null;
        if (_sensitive.Contains(command.ToLower()))
        {
            foreach (DictionaryEntry entry in _applications)
            {
                if (entry.Key is string key && string.Equals(key, command, StringComparison.OrdinalIgnoreCase))
                {
                    factory = entry.Value;
                    break;
                }
            }
        }
        Opened.Add(new OpenedApplication(command, ((Delegate)factory).DynamicInvoke()?.GetType().FullName));
        __result = HelpNode;
    }

    private static Type EmitApplication(string assemblyName, string fullName, Type application)
    {
        AssemblyBuilder assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName(assemblyName), AssemblyBuilderAccess.Run);
        TypeBuilder type = assembly.DefineDynamicModule(assemblyName).DefineType(fullName, TypeAttributes.Public | TypeAttributes.Class, application);
        type.DefineDefaultConstructor(MethodAttributes.Public);
        return type.CreateType();
    }

    /// <summary>A factory that is a static method on a non-generic type, the shape an ITAPI
    /// build without the <c>RegisterApplication&lt;T&gt;</c> closure would store.</summary>
    private static Delegate StaticFactory(Type contractApplication, Type application)
    {
        AssemblyBuilder assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("MoreShipUpgradesFactories"), AssemblyBuilderAccess.Run);
        TypeBuilder type = assembly.DefineDynamicModule("MoreShipUpgradesFactories").DefineType("MoreShipUpgrades.UI.Application.ContractApplicationFactory",
            TypeAttributes.Public | TypeAttributes.Class | TypeAttributes.Abstract | TypeAttributes.Sealed);
        MethodBuilder create = type.DefineMethod("Create", MethodAttributes.Public | MethodAttributes.Static, application, Type.EmptyTypes);
        ILGenerator il = create.GetILGenerator();
        il.Emit(OpCodes.Newobj, contractApplication.GetConstructor(Type.EmptyTypes));
        il.Emit(OpCodes.Ret);
        return Delegate.CreateDelegate(_factoryType, type.CreateType().GetMethod("Create"));
    }
}

/// <summary>The emitted ITAPI bodies call into the test assembly; a dynamic assembly may only
/// reach public members of public types there.</summary>
public static class LguTerminalFixtureCallbacks
{
    public static bool ContainsApplication(string command) => LguTerminalFixture.ContainsApplication(command);

    public static void CustomParser(ref Terminal __instance, ref TerminalNode __result)
        => LguTerminalFixture.CustomParser(ref __instance, ref __result);
}

/// <summary>
/// What 'contracts' resolves to in each state. Every row runs the production takeover, the
/// production <see cref="LategameUpgradesShopSuppression.Suppressing"/> predicate and real
/// Harmony; only the netcode session (<see cref="LategameUpgradesCompat"/>) and the config
/// entry are set by the test.
/// </summary>
internal static class LguTakeoverRows
{
    internal const string ShapeArgument = "--itapi-shape";
    private const string LogPrefix = "[MoonContracts][Terminal]";

    /// <summary>Main-process rows, after <see cref="LguTerminalFixture.Install"/>(Supported) and Apply.</summary>
    internal static void Supported()
    {
        int problems = Problems().Count;
        var terminal = new Terminal();
        TerminalNode ours = Page(terminal);
        Check(MoonContractLguTerminalTakeover.ContainsApplication("contracts")
            && MoonContractLguTerminalTakeover.ContainsApplication("contract")
            && !MoonContractLguTerminalTakeover.ContainsApplication("contractlist"),
            "The takeover's ITAPI registry lookup does not see LGU's two words only.");

        Host(suppress: true);
        Resolves(terminal, "contracts", ours, "host, shop suppressed");
        Resolves(terminal, "CONTRACTS", ours, "host, shop suppressed, upper case (LGU registered the word case-insensitively)");
        OpensContractApplication(terminal, "contract", "singular 'contract' while the shop is suppressed");
        Check(MoonContractLguTerminalTakeover.CanTakeOverContracts, "The takeover is not reported active on a suppressing host.");

        Host(suppress: false);
        OpensContractApplication(terminal, "contracts", "host with shop suppression off");
        OpensContractApplication(terminal, "contract", "singular 'contract' with suppression off");
        Check(!MoonContractLguTerminalTakeover.CanTakeOverContracts, "The takeover is reported active with suppression off.");

        Session(server: true, suppress: false);
        OpensContractApplication(terminal, "contracts", "host in a session with suppression off");
        Session(server: true, suppress: true);
        Resolves(terminal, "contracts", ours, "host in a session with suppression on");

        Session(server: false, suppress: false);
        Resolves(terminal, "contracts", ours, "connected client whose own config says false");
        Check(MoonContractLguTerminalTakeover.CanTakeOverContracts, "The takeover is not active on a client whose own config is false.");
        OpensContractApplication(terminal, "contract", "singular 'contract' on a client");
        Session(server: false, suppress: true);
        Resolves(terminal, "contracts", ours, "connected client, config true");

        // The host's switch is read on every command, not captured at startup.
        Host(suppress: true);
        Resolves(terminal, "contracts", ours, "host after switching suppression back on");
        Host(suppress: false);
        OpensContractApplication(terminal, "contracts", "host after switching suppression off again");
        Host(suppress: true);

        // A reloaded scene brings a new Terminal; it gets its own page.
        var second = new Terminal();
        Resolves(second, "contracts", Page(second), "second terminal");
        Check(!ReferenceEquals(Page(second), ours), "A second terminal reused the first terminal's page.");

        // Whitespace makes ITAPI read a different command; nothing opens and nothing is taken over.
        Vanilla(terminal, "contracts ", "'contracts' with a trailing space");

        // LGU installed with its contracts disabled: the word is simply not registered.
        LguTerminalFixture.Unregister("contracts");
        try
        {
            Vanilla(terminal, "contracts", "LGU contracts disabled");
            Check(!MoonContractLguTerminalTakeover.CanTakeOverContracts, "The takeover is active with no application on 'contracts'.");

            // Another mod's application on the word keeps it, suppressed shop or not.
            LguTerminalFixture.Register("contracts", LguTerminalFixture.ForeignApplication);
            TerminalNode foreign = LguTerminalFixture.Submit(terminal, "contracts");
            Check(ReferenceEquals(foreign, LguTerminalFixture.HelpNode)
                && LguTerminalFixture.Opened.Count == 1 && LguTerminalFixture.Opened[0].Application == LguTerminalFixture.ForeignApplicationName,
                "Another mod's 'contracts' application was taken over.");
            Check(!MoonContractLguTerminalTakeover.CanTakeOverContracts, "The takeover is active over another mod's application.");
            LguTerminalFixture.Unregister("contracts");
        }
        finally
        {
            LguTerminalFixture.Register("contracts", LguTerminalFixture.ContractApplication);
        }
        Resolves(terminal, "contracts", ours, "LGU's application registered again");

        Check(Problems().Count == problems, "ITAPI and LGU as installed produced a takeover warning:\n" + string.Join("\n", Problems()));
    }

    /// <summary>Child-process rows for an absent or reshaped install. Returns the terminal the
    /// rows typed on, for suite-specific follow-up rows.</summary>
    internal static Terminal Unsupported(ItapiShape shape)
    {
        var terminal = new Terminal();
        TerminalNode ours = Page(terminal);
        foreach ((bool server, bool inSession, bool suppress, string state) in new[]
        {
            (true, false, true, "host, shop suppressed"),
            (true, false, false, "host, suppression off"),
            (false, true, false, "connected client, own config false"),
        })
        {
            LategameUpgradesCompat.IsInSession = inSession;
            LategameUpgradesCompat.IsServerPeer = server;
            ContractsBootstrap.SuppressLguContractShop.Value = suppress;
            string subject = shape + ", " + state;

            for (int repeat = 0; repeat < 2; repeat++)
            {
                TerminalNode result = LguTerminalFixture.Submit(terminal, "contracts");
                Check(!ReferenceEquals(result, ours), subject + ": 'contracts' was taken over by an install the takeover cannot verify.");
                Check(!MoonContractLguTerminalTakeover.CanTakeOverContracts, subject + ": the takeover is reported active.");
                switch (shape)
                {
                    case ItapiShape.LguAbsent:
                    case ItapiShape.ItapiAbsent:
                    case ItapiShape.PostfixMissing:
                        Check(ReferenceEquals(result, Terminal.UnknownWordNode) && LguTerminalFixture.Opened.Count == 0,
                            subject + ": 'contracts' is not the unregistered vanilla word.");
                        break;
                    case ItapiShape.ParserReshaped:
                        // By-value parameters: ITAPI opens LGU but cannot replace the parse result.
                        Check(OpenedContractApplication("contracts"), subject + ": LGU's application did not open.");
                        break;
                    default:
                        Check(ReferenceEquals(result, LguTerminalFixture.HelpNode) && OpenedContractApplication("contracts"),
                            subject + ": 'contracts' did not stay with LGU's application.");
                        break;
                }
            }
        }

        string expected = shape switch
        {
            ItapiShape.LguAbsent => "Lategame Upgrades type MoreShipUpgrades.UI.Application.ContractApplication not found",
            ItapiShape.ItapiAbsent => "Interactive Terminal API InteractiveTerminalAPI.UI.InteractiveTerminalManager not found",
            ItapiShape.RegistryRenamed => "InteractiveTerminalAPI.UI.InteractiveTerminalManager.registeredApplications not found",
            ItapiShape.NonGenericFactory => "factory for 'contracts' has no RegisterApplication<T> closure type argument",
            ItapiShape.ParserReshaped => "TerminalPatcher.CustomParser(ref Terminal, ref TerminalNode) not found",
            ItapiShape.PostfixMissing => "Harmony postfix InteractiveTerminalAPI.Patches.TerminalComponents.TerminalPatcher.CustomParser on Terminal.ParsePlayerSentence not found",
            _ => throw new ArgumentOutOfRangeException(nameof(shape)),
        };
        List<string> problems = Problems();
        Check(problems.Count == 1 && problems[0].Contains(expected) && problems[0].Contains("'contractlist'"),
            shape + ": expected exactly one " + LogPrefix + " line naming '" + expected + "' and the contractlist fallback, got:\n" + string.Join("\n", problems));
        bool info = shape == ItapiShape.LguAbsent;
        Check(ContractsBootstrap.Log.Warnings.Contains(problems[0]) != info,
            shape + (info ? ": LGU absent is an expected install and must log at info, not warning." : ": a reshaped install must log a warning."));
        return terminal;
    }

    /// <summary>Starts one child process per unsupported shape; takeover state is per process.</summary>
    internal static void RunUnsupportedShapes()
    {
        foreach (ItapiShape shape in Enum.GetValues(typeof(ItapiShape)).Cast<ItapiShape>().Where(shape => shape != ItapiShape.Supported))
        {
            var start = new ProcessStartInfo(Environment.ProcessPath)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
            };
            start.ArgumentList.Add(ShapeArgument);
            start.ArgumentList.Add(shape.ToString());
            using Process child = Process.Start(start);
            string output = child.StandardOutput.ReadToEnd();
            string error = child.StandardError.ReadToEnd();
            Check(child.WaitForExit(30000) && child.ExitCode == 0,
                $"Takeover shape {shape} failed (exit {(child.HasExited ? child.ExitCode.ToString() : "timeout")}):\n{error}{output}");
        }
    }

    internal static ItapiShape? RequestedShape(string[] args)
    {
        int index = Array.IndexOf(args, ShapeArgument);
        return index >= 0 && index + 1 < args.Length ? Enum.Parse<ItapiShape>(args[index + 1]) : null;
    }

    internal static void Host(bool suppress)
    {
        LategameUpgradesCompat.IsInSession = false;
        LategameUpgradesCompat.IsServerPeer = false;
        ContractsBootstrap.SuppressLguContractShop.Value = suppress;
    }

    internal static void Session(bool server, bool suppress)
    {
        LategameUpgradesCompat.IsInSession = true;
        LategameUpgradesCompat.IsServerPeer = server;
        ContractsBootstrap.SuppressLguContractShop.Value = suppress;
    }

    internal static TerminalNode Page(Terminal terminal)
    {
        Check(MoonContractsTerminalCommand.TryGetPage(terminal, out TerminalNode page) && page != null, "The contract list has no page.");
        return page;
    }

    private static void Resolves(Terminal terminal, string typed, TerminalNode expected, string state)
    {
        TerminalNode result = LguTerminalFixture.Submit(terminal, typed);
        Check(ReferenceEquals(result, expected), $"{state}: '{typed}' did not resolve to the contract list.");
        Check(LguTerminalFixture.Opened.Count == 0, $"{state}: '{typed}' still opened {string.Join(", ", LguTerminalFixture.Opened.Select(o => o.Application))}.");
    }

    private static void OpensContractApplication(Terminal terminal, string typed, string state)
    {
        TerminalNode result = LguTerminalFixture.Submit(terminal, typed);
        Check(ReferenceEquals(result, LguTerminalFixture.HelpNode) && OpenedContractApplication(typed),
            $"{state}: '{typed}' did not open LGU's ContractApplication.");
    }

    private static void Vanilla(Terminal terminal, string typed, string state)
    {
        TerminalNode result = LguTerminalFixture.Submit(terminal, typed);
        Check(ReferenceEquals(result, Terminal.UnknownWordNode) && LguTerminalFixture.Opened.Count == 0,
            $"{state}: '{typed}' was not left to the vanilla parser.");
    }

    private static bool OpenedContractApplication(string typed)
        => LguTerminalFixture.Opened.Count == 1
            && LguTerminalFixture.Opened[0].Command == typed
            && LguTerminalFixture.Opened[0].Application == LguTerminalFixture.ContractApplicationName;

    /// <summary>Takeover log lines other than the one-time "prefix attached" notice.</summary>
    private static List<string> Problems()
        => ContractsBootstrap.Log.Warnings.Concat(ContractsBootstrap.Log.Infos)
            .Where(line => line.StartsWith(LogPrefix, StringComparison.Ordinal) && !line.Contains("prefix attached"))
            .ToList();

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
