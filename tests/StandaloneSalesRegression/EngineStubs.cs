namespace UnityEngine
{
    public class Object
    {
        public bool Destroyed;
        public static T FindObjectOfType<T>() where T : class => Terminal.Current as T;
        public static bool operator ==(Object a, Object b) => ReferenceEquals(a, b)
            || (ReferenceEquals(a, null) && b.Destroyed) || (ReferenceEquals(b, null) && a.Destroyed);
        public static bool operator !=(Object a, Object b) => !(a == b);
        public override bool Equals(object other) => ReferenceEquals(this, other);
        public override int GetHashCode() => base.GetHashCode();
    }
    public static class JsonUtility
    {
        public static string ToJson(object value) => "{}";
        public static T FromJson<T>(string value) => default;
    }
}
namespace BepInEx
{
    public sealed class BepInPlugin : Attribute
    { public BepInPlugin(string guid, string name, string version) { } }
    public sealed class BepInDependency : Attribute
    {
        public enum DependencyFlags { HardDependency = 1, SoftDependency = 2 }
        public BepInDependency(string guid, DependencyFlags flags) { }
    }
    public class BaseUnityPlugin
    { public Logging.ManualLogSource Logger { get; } = new(); }
}
namespace BepInEx.Logging
{
    public sealed class ManualLogSource
    {
        public void LogInfo(object text) { }
        public void LogWarning(object text) { }
        public void LogError(object text) { }
    }
}
namespace Y4NGZCore.Modules.Monitor
{
    public static class MonitorArbiter { public static void SubscribeToShipLayout() { } }
}
namespace Y4NGZCore.Modules.ShipSystems
{
    public static class ShipPresentationScopes { public static void RegisterCapabilities() { } }
}
