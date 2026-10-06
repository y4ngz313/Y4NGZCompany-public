// Minimal Unity boundary for exercising the real scan pool binding/restore code.
namespace UnityEngine {
 public class DefaultExecutionOrder : System.Attribute { public DefaultExecutionOrder(int n) {} }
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
  public T GetComponent<T>() where T:class=>Children.OfType<T>().FirstOrDefault();
  public T GetComponentInParent<T>() where T:class=>GetComponent<T>();
  public T[] GetComponentsInChildren<T>(bool inactive)=>Children.OfType<T>().ToArray();
 }
 public class MonoBehaviour:Component {} public class RectTransform:Component {}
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
public class ScanNodeProperties:UnityEngine.Component { public string headerText="Fuel"; }
public class GrabbableObject:UnityEngine.Component { public void SetScrapValue(int value){} }
public class HUDManager:UnityEngine.MonoBehaviour { public Dictionary<UnityEngine.RectTransform,ScanNodeProperties> scanNodes=new(); }
namespace HarmonyLib {
 public class HarmonyPatch:System.Attribute { public HarmonyPatch(){} public HarmonyPatch(System.Type t,string s){} }
 public class HarmonyPrefix:System.Attribute {}
 public class HarmonyPostfix:System.Attribute {}
 public class HarmonyPriority:System.Attribute { public HarmonyPriority(int n){} }
 public static class Priority { public const int Last=0; }
}
namespace Y4NGZCompany.ShipSystems.Fuel {
 internal class FuelLootItem:UnityEngine.MonoBehaviour { internal float FuelValue=7.25f; internal void RefreshScanText() {} }
 internal static class FuelTerminalSprite {
  internal const string Icon="<sprite name=\"ship_fuel\" tint=1>";
  static TMPro.TMP_SpriteAsset asset=new();
  internal static void Install(TMPro.TMP_Text text) { text.spriteAsset??=asset;text.richText=true; }
 }
}

namespace Y4NGZCompany.Bootstrap { internal static class ShipSystemsBootstrap { internal static Logger Log = new(); internal class Logger { internal void LogInfo(string text){} } } }

namespace Y4NGZCompany.ShipSystems.Fuel { internal class FuelChuteController : UnityEngine.MonoBehaviour {} }
