// The capacitor's rules, door tracker, effect, the refit lifecycle and the teardown registry are
// linked production files. These types represent only their Unity/vanilla environment and the
// bootstrap that holds the registry.
namespace UnityEngine
{
    public class Object
    {
        // Unity's fake null: a destroyed object compares equal to null while the reference lives on.
        public bool Destroyed;

        // The scene's live object, as FindObjectOfType sees it; a destroyed one is never found.
        public static Object SceneObject;

        public static T FindObjectOfType<T>() where T : Object
            => SceneObject is T found && !found.Destroyed ? found : null;
        public static bool operator ==(Object a, Object b) => ReferenceEquals(a, b)
            || (ReferenceEquals(a, null) && b.Destroyed) || (ReferenceEquals(b, null) && a.Destroyed);
        public static bool operator !=(Object a, Object b) => !(a == b);
        public override bool Equals(object other) => ReferenceEquals(this, other);
        public override int GetHashCode() => base.GetHashCode();
    }

    public class MonoBehaviour : Object { }
    public sealed class Transform : Object { }
    public sealed class GameObject : Object { }
}

// The two serialized vanilla fields the capacitor reads and writes, at their vanilla defaults.
public class HangarShipDoor : UnityEngine.MonoBehaviour
{
    public float doorPower = 1f;
    public float doorPowerDuration = 20f;
}

namespace Y4NGZCompany.Bootstrap
{
    internal static class ShipLayoutBootstrap
    {
        internal static readonly Y4NGZCompany.ShipSystems.Layout.RefitRegistrations Registrations
            = new Y4NGZCompany.ShipSystems.Layout.RefitRegistrations();
    }
}
