using System;
using System.Reflection;
using Y4NGZCompany.Experience.UITheme;

/// <summary>
/// Injects the optional-mod probe without loading BepInEx. The reflection lookup lets the same
/// behavioral rows compile on the base revision: without the new probe, the VR step-aside rows
/// still run against the old Hairline, visor and settings APIs and fail their behavior assertions.
/// </summary>
internal static class LcvrProbeFixture
{
    private static readonly Type Probe = typeof(HudThemePackages).Assembly.GetType("Y4NGZUI.LcvrSession");
    private static readonly MethodInfo Reset = Probe?.GetMethod("ResetForTests", BindingFlags.NonPublic | BindingFlags.Static);
    private static readonly PropertyInfo Mode = Probe?.GetProperty("InVr", BindingFlags.NonPublic | BindingFlags.Static);

    internal static bool InVr => Mode != null && (bool)Mode.GetValue(null);

    internal static void Configure(Func<string, bool> isLoaded, Func<string, Type> findType = null,
        Action<string> warning = null, Action<string> info = null)
    {
        if (Reset == null)
            return;

        // The base revision's ResetForTests has no info seam: pass only the parameters it declares.
        object[] all = { isLoaded, findType, warning, info };
        var args = new object[Reset.GetParameters().Length];
        Array.Copy(all, args, args.Length);
        Reset.Invoke(null, args);
    }

    internal static void Absent() => Configure(_ => false);
}
