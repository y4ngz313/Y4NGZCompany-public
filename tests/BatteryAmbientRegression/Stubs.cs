namespace UnityEngine {
 public class AudioClip {}
 public enum AudioRolloffMode { Linear, Custom }
 public enum AudioSourceCurveType { CustomRolloff }
 public struct Keyframe {public Keyframe(float time,float value){}}
 public class AnimationCurve {public AnimationCurve(params Keyframe[] keys){}}
 public class Transform {public Transform parent;public void SetParent(Transform p,bool world)=>parent=p;}
 public class GameObject {public Transform transform=new();public bool activeInHierarchy=true; public GameObject(string name=""){} public T AddComponent<T>() where T:Component,new(){T component=new();component.transform=transform;return component;}}
 public class Component {public Transform transform;}
 public class AudioSource : Component {public AudioClip clip;public bool loop,playOnAwake,isPlaying;public int playCount;public float spatialBlend,dopplerLevel,minDistance,maxDistance,volume;public AudioRolloffMode rolloffMode;public void Play(){isPlaying=true;playCount++;}public void Stop()=>isPlaying=false;public void SetCustomCurve(AudioSourceCurveType type,AnimationCurve curve){}}
 public static class Time {public static float unscaledTime=10,unscaledDeltaTime=.1f;}
}
namespace Y4NGZCore.Diagnostics {
 public static class ModuleLog {public static readonly TestLog ShipSystems=new();}
 public sealed class TestLog {public void LogInfo(string message){}}
}
public class StartOfRound {public static StartOfRound Instance;public bool shipHasLanded,inShipPhase,shipIsLeaving;}
namespace Unity.Netcode {
 public sealed class NetworkManager {public static NetworkManager Singleton=new(){IsListening=true,IsServer=true};public bool IsListening,IsServer;}
}
namespace Y4NGZCompany.ShipSystems.Layout {
 // Rows set the role here; the linked production calls Core's real NetworkRole over the stub manager.
 internal static class ShipSystemsController {internal static bool Server{get=>Unity.Netcode.NetworkManager.Singleton.IsServer;set=>Unity.Netcode.NetworkManager.Singleton.IsServer=value;}}
}
namespace Y4NGZCompany.ShipSystems.Power {
 internal sealed partial class ExternalBatteryStation {
  internal class Controller {public bool Server=true;public int AlarmStopBroadcasts;public bool BatteryBroken,ShipPowerOnline=true;public UnityEngine.AudioClip BatteryWorkingLoopClip=new(),BatteryBrokenLoopClip=new(),BatteryAlarmClip=new();public void RequestBatteryAudioClips(){}public void BroadcastBatteryAlarmStop(){if(Server)AlarmStopBroadcasts++;}}
  internal Controller _controller=new(); private UnityEngine.GameObject _root=new(),_brokenBatteryDrop;
  internal bool HasTrackedAttackers {get;set;}
  private bool _batteryAudioRequested;private float _workingLoopDuckUntil;
  private UnityEngine.AudioSource _workingLoopSource,_brokenLoopSource;
  private void TickWorkingArcs(bool working){}
  internal void Tick()=>TickBatteryLoops();internal void Break(){_controller.BatteryBroken=true;_controller.ShipPowerOnline=false;_brokenBatteryDrop=new();}internal void Repair(){_controller.BatteryBroken=false;_controller.ShipPowerOnline=true;}
  internal bool Working=>_workingLoopSource?.isPlaying??false;internal bool Broken=>_brokenLoopSource?.isPlaying??false;
  internal float WorkingVolume=>_workingLoopSource?.volume??0;internal float BrokenVolume=>_brokenLoopSource?.volume??0;
  internal UnityEngine.AudioSource Alarm=>_sabotageAlarmSource;
  internal void Dispose(){DisposeBatteryAudio();_root=null;}
  internal void RebuildRoot(){_root=new();}
  internal void DeferRoot(){_root=null;}
 }
}
