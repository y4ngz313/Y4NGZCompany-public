namespace UnityEngine {
 public class AudioClip {}
 public enum AudioRolloffMode { Linear }
 public class Transform {public void SetParent(Transform p,bool world){}}
 public class GameObject {public Transform transform=new(); public GameObject(string name=""){} public T AddComponent<T>() where T:new()=>new();}
 public class AudioSource {public AudioClip clip;public bool loop,playOnAwake,isPlaying;public float spatialBlend,minDistance,maxDistance,volume;public AudioRolloffMode rolloffMode;public void Play()=>isPlaying=true;public void Stop()=>isPlaying=false;}
 public static class Time {public static float unscaledTime=10,unscaledDeltaTime=.1f;}
 public static class Mathf {public static float Max(float x,float y)=>Math.Max(x,y);public static float MoveTowards(float a,float b,float step)=>a<b?Math.Min(a+step,b):Math.Max(a-step,b);}
}
public class StartOfRound {public static StartOfRound Instance;public bool shipHasLanded,inShipPhase;}
namespace Y4NGZCompany.ShipSystems.Power {
 internal sealed partial class ExternalBatteryStation {
  internal class Controller {public bool BatteryBroken,ShipPowerOnline=true;public UnityEngine.AudioClip BatteryWorkingLoopClip=new(),BatteryBrokenLoopClip=new();public void RequestBatteryAudioClips(){}}
  internal Controller _controller=new(); private UnityEngine.GameObject _root=new(),_brokenBatteryDrop;
  private bool _batteryAudioRequested;private float _workingLoopDuckUntil;
  private UnityEngine.AudioSource _workingLoopSource,_brokenLoopSource;
  private void TickWorkingArcs(bool working){}
  internal void Tick()=>TickBatteryLoops();internal void Break(){_controller.BatteryBroken=true;_controller.ShipPowerOnline=false;_brokenBatteryDrop=new();}internal void Repair(){_controller.BatteryBroken=false;_controller.ShipPowerOnline=true;}
  internal bool Working=>_workingLoopSource?.isPlaying??false;internal bool Broken=>_brokenLoopSource?.isPlaying??false;
  internal float WorkingVolume=>_workingLoopSource?.volume??0;internal float BrokenVolume=>_brokenLoopSource?.volume??0;
 }
}
