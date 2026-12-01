// The game types BlacksiteCourierDroneLink names beyond Vector3 (tests/_Shared/UnityVector3.cs), so
// it compiles here without a Unity reference. Anything the linked source does not use is
// deliberately absent, so a future dependency on a Unity API fails to compile rather than diverging.
namespace UnityEngine
{
    public class Transform
    {
    }
}

public class EnemyAI
{
}
