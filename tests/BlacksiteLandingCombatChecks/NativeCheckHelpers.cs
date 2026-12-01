using System;
using System.Globalization;
using System.Threading.Tasks;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

// The helpers the door, coil/hazard and melee check files share through `using static`. Harmony
// finds the prefixes here by name, so a patch on one of them names this class.
internal static class BlacksiteNativeCheckHelpers
{
    internal static bool Skip() => false;
    internal static bool True(ref bool __result) { __result = true; return false; }
    internal static bool False(ref bool __result) { __result = false; return false; }
    internal static bool ServerTime(ref double __result) { __result = Time.timeAsDouble; return false; }
    internal static bool OneShot() => false;
    internal static bool WriteWeapon(object __instance, object[] __args)
    {
        var variable = AccessTools.Field(__instance.GetType(), "_weaponState").GetValue(__instance);
        AccessTools.Field(variable.GetType(), "m_InternalValue").SetValue(variable, __args[0]);
        return false;
    }
    internal static bool WriteVariable<T>(NetworkVariableBase __instance, T value)
    { AccessTools.Field(__instance.GetType(), "m_InternalValue").SetValue(__instance, value); return false; }
    internal static bool ReadyAim<T>(ref T __result) { __result = (T)Enum.Parse(typeof(T), "Ready"); return false; }

    internal static object Get(object o, string n) => AccessTools.Field(o.GetType(), n).GetValue(o);
    internal static void Set(object o, string n, object v) => AccessTools.Field(o.GetType(), n).SetValue(o, v);
    internal static object Prop(object o, string n) => AccessTools.Property(o.GetType(), n).GetValue(o);
    internal static object Call(object o, string n, params object[] a) => AccessTools.Method(o.GetType(), n).Invoke(o, a);
    internal static void Check(bool ok, string why) { if (!ok) throw new Exception(why); }

    internal static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
    internal static string F(double v) => v.ToString("0.00", CultureInfo.InvariantCulture);
    internal static string F(float v) => v.ToString("0.00", CultureInfo.InvariantCulture);
    internal static string V(Vector3 v) => "(" + F(v.x) + ", " + F(v.y) + ", " + F(v.z) + ")";
    internal static string Name(object o) => o is Component c && c != null ? c.name : "none";

    internal static async Task NextFrame()
    {
        int frame = Time.frameCount;
        do { await Task.Yield(); } while (Time.frameCount == frame);
    }

    internal static void Singleton(Type type, object value)
    {
        var setter = AccessTools.PropertySetter(type, "Instance");
        if (setter != null) { setter.Invoke(null, new[] { value }); return; }
        AccessTools.Field(type, "Instance").SetValue(null, value);
    }

    internal sealed class Member
    {
        internal EnemyAI Ai; internal NavMeshAgent Agent; internal object Navigator; internal bool Due = true;
    }
}
