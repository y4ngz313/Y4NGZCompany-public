namespace UnityEngine {
 public class Transform { public void SetParent(Transform t,bool b){} }
 public class GameObject { public GameObject(string n=""){} public int layer;public Transform transform=new();public T AddComponent<T>() where T:new()=>new(); }
 public class BoxCollider {public bool isTrigger,enabled=true;public Vector3 center,size;public Vector3 ClosestPoint(Vector3 p)=>new(0,0,0);}
 public record struct Vector3(float x,float y,float z){public static float Distance(Vector3 a,Vector3 b)=>MathF.Sqrt((a.x-b.x)*(a.x-b.x)+(a.y-b.y)*(a.y-b.y)+(a.z-b.z)*(a.z-b.z));}
 public struct Bounds {public Vector3 center,size;}
 public static class Mathf {public static int Clamp(int x,int a,int b)=>Math.Clamp(x,a,b);}
 public static class Time {public static float unscaledTime;}
 public enum QueryTriggerInteraction {Ignore}
 public static class Physics {public static bool Blocked;public static bool Linecast(Vector3 a,Vector3 b,int m,QueryTriggerInteraction q)=>Blocked;}
}
public class StartOfRound {public bool inShipPhase=true;public static StartOfRound Instance=new();public int collidersAndRoomMaskAndDefault;}
namespace Y4NGZCompany.ShipSystems.Layout {
 internal sealed partial class ShipSystemsController {public static bool Server=true;public static bool IsServerRuntime()=>Server; public bool BatteryBroken;public int Breaks,Warnings,DamageFeedback,SabotageFeedback;public void PlayBatterySabotageFeedback(UnityEngine.Vector3 p,int n,bool c){SabotageFeedback++;}public void PlayBatteryDamageFeedback(bool c){DamageFeedback++;}public void NotifyBatteryCriticalFromServer(){Warnings++;}public void BreakBattery(string r){Breaks++;BatteryBroken=true;} }
}
namespace Y4NGZCompany.ShipSystems.Power {
 internal class BatteryDamageReceiver {internal ExternalBatteryStation Station;}
 internal static class BatteryAssetLoader {internal static bool TryGetLocalRendererBounds(UnityEngine.Transform t,UnityEngine.GameObject g,out UnityEngine.Bounds b){b=new();return true;}}
 internal sealed partial class ExternalBatteryStation {
  internal readonly Y4NGZCompany.ShipSystems.Layout.ShipSystemsController _controller=new();private UnityEngine.GameObject _root=new(),_batteryBody=new();private UnityEngine.Vector3 _socketWorldPosition;
  private int _sabotageHits;private float _lastSabotageHitAt;private bool _criticalAnnounced;private readonly List<int> _currentSaboteurs=new();internal int Required=6;
  internal ExternalBatteryStation(){BuildDamageReceiver();} private void ClearActiveSaboteurs(){}private int GetRequiredSabotageHits()=>Required;
  private void DecaySabotageHits(){if(_sabotageHits>0 && UnityEngine.Time.unscaledTime-_lastSabotageHitAt>=25){_sabotageHits=0;_criticalAnnounced=false;}}
  internal void Repair(){_controller.BatteryBroken=false;_sabotageHits=0;_criticalAnnounced=false;UpdateDamageReceiver();}
 }
}

namespace Y4NGZCompany.Bootstrap { internal static class ShipSystemsBootstrap {internal static Logger Log=new();internal class Logger {internal void LogInfo(string text){}}} }

public class InteractTrigger {public bool interactable=true;public string disabledHoverTip;}
public class StartMatchLever {public InteractTrigger triggerScript=new();}
public class HangarShipDoor {public void SetDoorButtonsEnabled(bool doorButtonsEnabled){}}
public class TVScript {public bool tvOn;public void TurnOffTVServerRpc(){tvOn=false;}}
namespace Y4NGZCompany.ShipSystems.Layout {
 internal sealed partial class ShipSystemsController {
  private bool? _appliedEmergencyProtocolActive,_appliedEmergencyInteractionLockout;private bool _lastInShipPhase=true,_shipPowerOnline=true;private bool _batteryBroken=>BatteryBroken;private float _power;
  internal static bool Landed;internal readonly StartMatchLever Lever=new();
  private static bool IsLandedOnMoon()=>Landed;private static bool IsServer()=>Server;
  private float GetPowerCapacity()=>100;private void BroadcastPowerState(){}private void ApplyShipPowerVisualState(bool powerOnline){}private void LogVerbose(string text){}
  private T FindObjectOfType<T>() where T:class=>typeof(T)==typeof(StartMatchLever)?Lever as T:null;
  internal void TestFailureComplete(){BatteryBroken=true;_shipPowerOnline=false;ApplyEmergencyProtocol(true);}
  internal void TestPhaseTick()=>TrackShipPhaseReset();
  internal void TestRestore(){BatteryBroken=false;_shipPowerOnline=true;ApplyEmergencyProtocol(false);}
 }
}
