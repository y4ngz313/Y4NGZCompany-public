namespace UnityEngine {
 public class Object {
  public static System.Collections.Generic.List<Y4NGZCompany.ShipSystems.Fuel.FuelSourceController> Sources=new();
  public static T[] FindObjectsOfType<T>(bool inactive)=>Sources.Cast<T>().ToArray();
  public static void Destroy(GameObject obj){obj.Destroyed=true;Sources.RemoveAll(s=>s.gameObject==obj);}
 }
 public class GameObject {public Scene scene=new();public bool Destroyed;}
 public class Scene {public bool Valid=true,isLoaded=true;public bool IsValid()=>Valid;}
 public static class Time {public static float unscaledTime;}
}
namespace Unity.Netcode {
 public class NetworkManager {public static NetworkManager Singleton;public bool IsServer,IsListening=true;}
 public class NetworkObject {public bool IsSpawned=true;public int Despawns;public UnityEngine.GameObject gameObject;public void Despawn(bool destroy){Despawns++;IsSpawned=false;if(destroy)UnityEngine.Object.Destroy(gameObject);}}
}
namespace Y4NGZCompany.Bootstrap {public static class ShipSystemsBootstrap {public static Logger Log=new();public class Logger {public void LogInfo(string s){}}}}
namespace Y4NGZCompany.ShipSystems.Fuel {
 public class FuelSourceController:UnityEngine.Object {public UnityEngine.GameObject gameObject=new();public Unity.Netcode.NetworkObject Net;public T GetComponent<T>() where T:class=>Net as T;}
}
