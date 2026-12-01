// Runs one first-party plugin's real config startup (migrations and binders, as in its Awake) against a BepInEx config
// folder, without the game, then checks that every shipped value and migration marker came through unchanged.
// One process = one game launch.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Security;
using BepInEx.Logging;

namespace ModpackConfigStartupDriver;

internal static class Program
{
    private static readonly string Usage =
        "ModpackConfigStartupDriver --plugin <" + string.Join("|", Plans.Names) + "> --dll <plugin.dll> --config-dir <BepInEx\\config dir>\n" +
        "  --expect <expect.tsv> --probe \"<dir;dir;...>\"\n" +
        "  exit 0 every expected value unchanged; 1 a value changed or missing, or a backup appeared; 2 usage or load error;\n" +
        "  3 a step threw something other than a call into the Unity engine";

    private static int Main(string[] args)
    {
        var opt = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int i = 0; i < args.Length; i += 2)
        {
            if (i + 1 >= args.Length || !args[i].StartsWith("--", StringComparison.Ordinal))
                return Fail($"unexpected argument {args[i]}");
            opt[args[i]] = args[i + 1];
        }
        foreach (string required in new[] { "--plugin", "--dll", "--config-dir", "--expect", "--probe" })
            if (!opt.ContainsKey(required)) return Fail($"missing {required}");
        if (!Plans.Names.Contains(opt["--plugin"])) return Fail($"unknown plugin {opt["--plugin"]}");

        string dll = Path.GetFullPath(opt["--dll"]);
        if (!File.Exists(dll)) return Fail($"{dll} does not exist");

        // Plugin assemblies and their dependencies are not in the driver's folder.
        var index = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [Path.GetFileNameWithoutExtension(dll)] = dll,
        };
        foreach (string root in new[] { Path.GetDirectoryName(dll) }.Concat(opt["--probe"].Split(';', StringSplitOptions.RemoveEmptyEntries)))
            if (Directory.Exists(root))
                foreach (string f in Directory.EnumerateFiles(root, "*.dll", SearchOption.AllDirectories))
                    index.TryAdd(Path.GetFileNameWithoutExtension(f), f);
        AssemblyLoadContext.Default.Resolving += (ctx, name) => index.TryGetValue(name.Name, out string p) ? ctx.LoadFromAssemblyPath(p) : null;

        List<ExpectRow> expect;
        try { expect = ExpectRow.Read(Path.GetFullPath(opt["--expect"])); }
        catch (Exception e) when (e is IOException || e is FormatException) { return Fail(e.Message); }

        return Run(opt["--plugin"], dll, Path.GetFullPath(opt["--config-dir"]), expect);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int Run(string plugin, string dll, string configDir, List<ExpectRow> expect)
    {
        Directory.CreateDirectory(configDir);
        var before = new HashSet<string>(Files(configDir), StringComparer.OrdinalIgnoreCase);
        BepInEx.Logging.Logger.Listeners.Add(new ConsoleListener());

        Launch launch;
        List<Step> steps;
        try
        {
            launch = Launch.Open(dll, configDir);
            steps = Plans.For(plugin, launch);
        }
        catch (Exception e) when (e is PlanException || e is IOException || e is BadImageFormatException || e is FileLoadException || e is ReflectionTypeLoadException)
        {
            return Fail(e.Message);
        }
        Console.WriteLine($"PLUGIN {plugin} version={launch.Meta.Version} dll={dll}");
        Console.WriteLine($"NOTE {launch.StaticLogSourcesSet} static ManualLogSource field(s) set");

        foreach (Step step in steps)
        {
            try
            {
                step.Run();
                Console.WriteLine($"STEP {step.Name} ok");
            }
            catch (PlanException e)
            {
                return Fail(e.Message);
            }
            catch (Exception e) when (StopLabel(step, e) != null)
            {
                Exception root = e.GetBaseException();
                Console.WriteLine($"STEP {step.Name} stopped at {StopLabel(step, e)}: {root.GetType().Name}: {Flat(root.Message)}");
            }
            catch (Exception e)
            {
                Console.WriteLine($"STEP {step.Name} threw: {Flat(e.ToString())}");
                return 3;
            }
            Console.WriteLine($"BOUND {launch.Config.Count} entr{(launch.Config.Count == 1 ? "y" : "ies")} in {Path.GetFileName(launch.Config.ConfigFilePath)}");
        }

        List<string> backups = Files(configDir).Where(f => !before.Contains(f) && f.Contains(".bak", StringComparison.OrdinalIgnoreCase)).ToList();

        var judge = new Judge(configDir, new[] { launch.Config }.Concat(launch.StaticConfigFiles()));
        foreach (ExpectRow row in expect) judge.Row(row);
        foreach (string backup in backups) Console.WriteLine($"BACKUP {backup}");

        if (judge.Changed == 0 && backups.Count == 0)
        {
            Console.WriteLine($"RESULT: OK - {judge.Same} value(s) unchanged ({judge.Bound} bound, {judge.FromFile} file)");
            return 0;
        }
        Console.WriteLine($"RESULT: FAIL - {judge.Changed} changed, {backups.Count} backup(s)");
        return 1;
    }

    // Where an allowed stop ended: a call into the Unity engine, or CSync's registration of a synced config. Unity's native
    // methods have no body outside the player and the runtime refuses the call; a static constructor that reaches one
    // fails with the same error wrapped in TypeInitializationException. Null when the step may not stop there.
    private static string StopLabel(Step step, Exception e)
    {
        Exception root = e.GetBaseException();
        if (step.EngineStopAllowed && root is SecurityException && root.Message.Contains("ECall", StringComparison.Ordinal))
            return "engine call";
        if (step.CSyncStopAllowed && new System.Diagnostics.StackTrace(root).GetFrame(0)?.GetMethod()?.DeclaringType?.Assembly.GetName().Name == "com.sigurd.csync")
            return "CSync registration";
        return null;
    }

    private static IEnumerable<string> Files(string configDir) =>
        Directory.EnumerateFiles(configDir, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(configDir, f).Replace('\\', '/'));

    private static string Flat(string text) => text.Replace("\r", "\\r").Replace("\n", "\\n");

    private static int Fail(string message)
    {
        Console.Error.WriteLine(message);
        Console.Error.WriteLine(Usage);
        return 2;
    }

    private sealed class ConsoleListener : ILogListener
    {
        public void LogEvent(object sender, LogEventArgs e) => Console.WriteLine($"LOG {e.Level} {e.Source.SourceName}: {Flat(e.Data?.ToString() ?? string.Empty)}");
        public void Dispose() { }
    }
}
