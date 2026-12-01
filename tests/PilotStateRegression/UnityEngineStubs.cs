// Y4NGZPerformance#45: the UnityEngine.Object surface PilotState.cs and Y4NGZJson.cs compile against; Vector3 is the
// shared stub. Anything the linked sources do not use is deliberately absent, so a future dependency on a Unity
// API fails to compile rather than silently diverging.
namespace UnityEngine
{
    // Unity's destroyed-equals-null operator is not modelled: nothing here destroys an object.
    public class Object
    {
        public string name { get; set; }
    }
}
