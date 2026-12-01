using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;

namespace ModpackConfigStartupDriver;

/// <summary>A plan that does not fit the loaded DLL (missing type, missing method, ambiguous name).</summary>
internal sealed class PlanException : Exception
{
    internal PlanException(string message) : base(message) { }
}

/// <summary>
/// One game launch of one plugin DLL: the BepInEx paths, the plugin's own ConfigFile, the plugin object, the log
/// source, and reflection helpers that run the plugin's real code by type and member name.
/// </summary>
internal sealed class Launch
{
    private const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    private readonly Type[] _types;

    internal string ConfigDir { get; }
    internal Assembly Asm { get; }
    internal Type PluginType { get; }
    internal BepInPlugin Meta { get; }
    internal ConfigFile Config { get; }
    internal ManualLogSource Log { get; }
    internal object Plugin { get; }
    internal int StaticLogSourcesSet { get; }

    private Launch(string configDir, Assembly asm)
    {
        ConfigDir = configDir;
        Asm = asm;
        _types = LoadableTypes(asm);
        PluginType = _types.FirstOrDefault(t => t.GetCustomAttribute<BepInPlugin>() != null)
            ?? throw new PlanException($"{asm.GetName().Name} has no [BepInPlugin] type");
        Meta = PluginType.GetCustomAttribute<BepInPlugin>();

        // Same construction as BaseUnityPlugin's constructor.
        Config = new ConfigFile(Path.Combine(configDir, Meta.GUID + ".cfg"), false, Meta);
        Log = BepInEx.Logging.Logger.CreateLogSource(Meta.Name);
        Plugin = RuntimeHelpers.GetUninitializedObject(PluginType);
        SetBackingField(typeof(BaseUnityPlugin), "Config", Plugin, Config);
        SetBackingField(typeof(BaseUnityPlugin), "Logger", Plugin, Log);
        StaticLogSourcesSet = FillStaticLogSources();
    }

    internal static Launch Open(string dll, string configDir)
    {
        // BepInEx.Paths is normally filled by the preloader; code that builds paths from it needs these.
        Directory.CreateDirectory(configDir);
        string root = Path.GetDirectoryName(configDir);
        SetPath("ConfigPath", configDir);
        SetPath("BepInExConfigPath", Path.Combine(configDir, "BepInEx.cfg"));
        SetPath("BepInExRootPath", root);
        SetPath("PluginPath", Path.Combine(root, "plugins"));
        SetPath("PatcherPluginPath", Path.Combine(root, "patchers"));
        SetPath("CachePath", Path.Combine(root, "cache"));
        return new Launch(configDir, Assembly.LoadFrom(dll));
    }

    internal Type TypeNamed(string name)
    {
        Type exact = _types.FirstOrDefault(t => t.FullName == name);
        if (exact != null) return exact;
        Type[] hits = _types.Where(t => t.Name == name).ToArray();
        if (hits.Length == 1) return hits[0];
        throw new PlanException(hits.Length == 0
            ? $"{Asm.GetName().Name} has no type {name}"
            : $"{name}: {hits.Length} types match by short name ({string.Join(", ", hits.Select(t => t.FullName))}); use the full name");
    }

    /// <summary>Runs the one method of that type, static (target null) or instance, whose parameters accept the arguments.</summary>
    internal object Call(string typeName, string method, object target, params object[] args)
    {
        MethodInfo m = Pick(TypeNamed(typeName).GetMethods(All).Where(x => x.Name == method && x.IsStatic == (target == null)), args, $"{typeName}.{method}");
        return Run(() => m.Invoke(target, args));
    }

    internal object New(string typeName, params object[] args)
    {
        ConstructorInfo c = Pick(TypeNamed(typeName).GetConstructors(All).Where(x => !x.IsStatic), args, $"{typeName} constructor");
        return Run(() => c.Invoke(args));
    }

    internal object Uninitialized(string typeName) => RuntimeHelpers.GetUninitializedObject(TypeNamed(typeName));

    internal object GetStatic(string typeName, string member)
    {
        Type type = TypeNamed(typeName);
        PropertyInfo p = type.GetProperty(member, All);
        if (p != null) return Run(() => p.GetValue(null));
        FieldInfo f = type.GetField(member, All) ?? throw new PlanException($"{typeName} has no static member {member}");
        return Run(() => f.GetValue(null));
    }

    internal void SetStatic(string typeName, string member, object value)
    {
        Type type = TypeNamed(typeName);
        FieldInfo f = type.GetField(member, All) ?? type.GetField($"<{member}>k__BackingField", All)
            ?? throw new PlanException($"{typeName} has no static field {member}");
        Run(() => { f.SetValue(null, value); return null; });
    }

    /// <summary>Every ConfigFile held in a static field (or static collection field) of the plugin assembly.</summary>
    internal List<ConfigFile> StaticConfigFiles()
    {
        var found = new List<ConfigFile>();
        foreach (Type t in _types)
        {
            if (t.ContainsGenericParameters) continue;
            foreach (FieldInfo f in t.GetFields(All | BindingFlags.DeclaredOnly))
            {
                if (!f.IsStatic) continue;
                bool single = typeof(ConfigFile).IsAssignableFrom(f.FieldType);
                if (!single && !typeof(IEnumerable<ConfigFile>).IsAssignableFrom(f.FieldType)) continue;
                try
                {
                    object v = f.GetValue(null);
                    if (single && v is ConfigFile one) found.Add(one);
                    else if (v is IEnumerable<ConfigFile> many) found.AddRange(many.Where(c => c != null));
                }
                catch (Exception)
                {
                    // A static initializer that needs the engine holds no ConfigFile this run could have filled.
                }
            }
        }
        return found.Distinct().ToList();
    }

    private static T Pick<T>(IEnumerable<T> candidates, object[] args, string what) where T : MethodBase
    {
        T[] fits = candidates.Where(m =>
        {
            ParameterInfo[] ps = m.GetParameters();
            return ps.Length == args.Length && ps.Select((p, i) => args[i] == null ? !p.ParameterType.IsValueType : p.ParameterType.IsInstanceOfType(args[i])).All(ok => ok);
        }).ToArray();
        if (fits.Length != 1) throw new PlanException($"{what}: {fits.Length} overloads accept ({string.Join(", ", args.Select(a => a?.GetType().Name ?? "null"))})");
        return fits[0];
    }

    private static object Run(Func<object> invoke)
    {
        try { return invoke(); }
        catch (TargetInvocationException e) when (e.InnerException != null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e.InnerException).Throw();
            throw;
        }
    }

    private int FillStaticLogSources()
    {
        int set = 0;
        foreach (Type t in _types)
        {
            if (t.ContainsGenericParameters) continue;
            foreach (FieldInfo f in t.GetFields(All | BindingFlags.DeclaredOnly))
            {
                if (!f.IsStatic || f.IsInitOnly || f.IsLiteral || f.FieldType != typeof(ManualLogSource)) continue;
                try { f.SetValue(null, Log); set++; }
                catch (Exception e) { Console.WriteLine($"NOTE static log source {t.FullName}.{f.Name} not set: {e.GetBaseException().GetType().Name}: {e.GetBaseException().Message}"); }
            }
        }
        return set;
    }

    private static Type[] LoadableTypes(Assembly asm)
    {
        try { return asm.GetTypes(); }
        catch (ReflectionTypeLoadException e) { return e.Types.Where(t => t != null).ToArray(); }
    }

    private static void SetBackingField(Type owner, string property, object target, object value)
    {
        FieldInfo f = owner.GetField($"<{property}>k__BackingField", All)
            ?? throw new PlanException($"{owner.Name} has no backing field for {property}");
        f.SetValue(target, value);
    }

    private static void SetPath(string name, string value)
    {
        PropertyInfo p = typeof(Paths).GetProperty(name, All);
        if (p == null) return;
        MethodInfo setter = p.GetSetMethod(true);
        if (setter != null) setter.Invoke(null, new object[] { value });
        else typeof(Paths).GetField($"<{name}>k__BackingField", All)?.SetValue(null, value);
    }
}
