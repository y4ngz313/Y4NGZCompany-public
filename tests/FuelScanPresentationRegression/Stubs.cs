// Minimal Unity boundary for exercising the real scan pool binding/restore code.
namespace UnityEngine {
 public class DefaultExecutionOrder : System.Attribute { public DefaultExecutionOrder(int n) {} }
 public class SerializeField : System.Attribute {}
 public struct Color {
  public float r,g,b,a; public Color(float r,float g,float b,float a) { this.r=r;this.g=g;this.b=b;this.a=a; }
  public static bool operator ==(Color x, Color y)=>x.r==y.r&&x.g==y.g&&x.b==y.b&&x.a==y.a;
  public static bool operator !=(Color x, Color y)=>!(x==y);
  public override bool Equals(object o)=>o is Color c&&this==c;
  public override int GetHashCode()=>System.HashCode.Combine(r,g,b,a);
 }
 public struct Color32 { byte r,g,b,a; public Color32(byte r,byte g,byte b,byte a){this.r=r;this.g=g;this.b=b;this.a=a;}
  public static implicit operator Color(Color32 c)=>new(c.r/255f,c.g/255f,c.b/255f,c.a/255f); }
 public class Canvas { public static event System.Action preWillRenderCanvases; public static void Render()=>preWillRenderCanvases?.Invoke(); }
 public class GameObject { public bool activeInHierarchy=true; public T AddComponent<T>() where T:new()=>new(); }
 public class Component {
  public GameObject gameObject=new(); public List<object> Children=new();
  private Transform _transform;
  public Transform transform=>_transform??=this as Transform??new Transform();
  public string name;
  public T GetComponent<T>() where T:class=>Children.OfType<T>().FirstOrDefault();
  public T GetComponentInParent<T>() where T:class=>GetComponent<T>();
  public T GetComponentInChildren<T>(bool inactive) where T:class=>GetComponent<T>();
  public T[] GetComponentsInChildren<T>(bool inactive)=>Children.OfType<T>().ToArray();
 }
 public class MonoBehaviour:Component { public Coroutine StartCoroutine(System.Collections.IEnumerator routine)=>new(); }
 public class Coroutine {}
 public class WaitForSeconds { public WaitForSeconds(float seconds) {} }
 public class Transform:Component { public Transform parent; public Vector3 position; }
 public struct Vector3 { public string ToString(string format)=>"(0,0,0)"; }
 public class RectTransform:Component {}
 public class Rigidbody:Component { public bool isKinematic,useGravity; public Vector3 velocity; }
 public class Renderer:Component {}
 public class LineRenderer:Component { public Color startColor,endColor; }
}
namespace UnityEngine.UI {
 public class Graphic:UnityEngine.Component { public UnityEngine.Color color; }
 public class Outline:UnityEngine.Component { public UnityEngine.Color effectColor; }
}
namespace TMPro {
 public class TMP_SubMeshUI:UnityEngine.UI.Graphic {}
 public class TMP_SpriteAsset {}
 public class TMP_Text:UnityEngine.UI.Graphic { public string text; public bool richText; public TMP_SpriteAsset spriteAsset; }
}
public class ScanNodeProperties:UnityEngine.Component { public string headerText="Fuel",subText; public int scrapValue; }
public class Item { public UnityEngine.GameObject spawnPrefab; public string itemName; }
public class GrabbableObject:UnityEngine.Component {
 public Item itemProperties; public UnityEngine.Rigidbody propBody; public string customGrabTooltip; public int scrapValue;
 public bool hasHitGround,reachedFloorTarget; public float fallTime; public UnityEngine.Vector3 startFallingPosition,targetFloorPosition;
 public void SetScrapValue(int value) { scrapValue=value; }
}
public class HUDManager:UnityEngine.MonoBehaviour { public Dictionary<UnityEngine.RectTransform,ScanNodeProperties> scanNodes=new(); }
namespace HarmonyLib {
 public class HarmonyPatch:System.Attribute { public HarmonyPatch(){} public HarmonyPatch(System.Type t,string s){} }
 public class HarmonyPrefix:System.Attribute {}
 public class HarmonyPostfix:System.Attribute {}
 public class HarmonyPriority:System.Attribute { public HarmonyPriority(int n){} }
 public static class Priority { public const int Last=0; }
}
namespace Y4NGZCompany.ShipSystems.Fuel {
 internal static class FuelItemSounds { internal static void TryAssign(Item item){} internal static void EnsureSource(UnityEngine.GameObject root){} }
 internal static class FuelRuntimeUtility { internal static void LogPrefabDiagnostics(string context,UnityEngine.GameObject root,Item item){} }
 internal static class FuelTerminalSprite {
  internal const string Icon="<sprite name=\"ship_fuel\" tint=1>";
  static TMPro.TMP_SpriteAsset asset=new();
  internal static void Install(TMPro.TMP_Text text) { text.spriteAsset??=asset;text.richText=true; }
 }
}

namespace Y4NGZCompany.Bootstrap { internal static class ShipSystemsBootstrap { internal static Logger Log = new(); internal class Logger { internal void LogInfo(string text){} internal void LogDebug(string text){} internal void LogWarning(string text){} } } }

namespace Y4NGZCompany.ShipSystems.Layout {
 internal sealed class ShipSystemsController { internal float Fuel { get; set; } internal float FuelCapacity { get; set; }=100f; }
}
namespace Y4NGZCompany.ShipSystems.Fuel {
 internal sealed partial class FuelChuteController : UnityEngine.MonoBehaviour {
  private bool _isOpen=false;
  private Y4NGZCompany.ShipSystems.Layout.ShipSystemsController _owner=null;
 }
}
