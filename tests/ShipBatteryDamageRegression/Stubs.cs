public class Item {
 public string itemName;
 public bool twoHanded,twoHandedAnimation,canBeGrabbedBeforeGameStart,disallowUtilitySlot,itemSpawnsOnGround,isConductiveMetal,isScrap,requiresBattery,automaticallySetUsingPower,syncGrabFunction,syncUseFunction,syncDiscardFunction,syncInteractLRFunction,allowDroppingAheadOfPlayer,meshOffset,canBeInspected;
 public float weight,batteryUsage,grabAnimationTime,verticalOffset;
 public int creditsWorth,minValue,maxValue,floorYOffset;
 public UnityEngine.Sprite itemIcon;
 public string[] toolTips;
 public UnityEngine.Vector3 restingRotation,rotationOffset,positionOffset;
}

namespace UnityEngine {
 public class Transform {
  public Vector3 position;public Quaternion rotation;public Transform parent;
  public void SetParent(Transform t,bool b){parent=t;}
  public void SetPositionAndRotation(Vector3 p,Quaternion r){position=p;rotation=r;}
  public bool IsChildOf(Transform t){for(Transform current=this;current!=null;current=current.parent)if(current==t)return true;return false;}
  // Owner stands in for the components on this transform's GameObject.
  public object Owner;public T GetComponentInParent<T>() where T:class{for(Transform current=this;current!=null;current=current.parent)if(current.Owner is T owner)return owner;return null;}
 }
 // #1461: BatteryDropMotion links for its pure fall curve; Update never runs here.
 public class MonoBehaviour { public Transform transform=new(); public bool enabled=true; }
 public class GameObject { public GameObject(string n=""){} public int layer;public Transform transform=new();public T AddComponent<T>() where T:new()=>new(); }
 public class Collider {public Transform transform=new();}
 public partial class BoxCollider : Collider {public bool isTrigger,enabled=true;public Vector3 center,size;public Vector3 ClosestPoint(Vector3 p)=>new(0,0,0);}
 public struct RaycastHit {public Collider collider;}
 public static class Time {public static float unscaledTime,realtimeSinceStartup,deltaTime;}
 public enum QueryTriggerInteraction {Ignore}
 public static class Physics {
  public static bool Blocked;public static RaycastHit[] Hits=Array.Empty<RaycastHit>();
  public static bool Linecast(Vector3 a,Vector3 b,int m,QueryTriggerInteraction q)=>Blocked;
  public static int RaycastNonAlloc(Vector3 origin,Vector3 direction,RaycastHit[] results,float length,int mask,QueryTriggerInteraction query){
   int count=Math.Min(Hits.Length,results.Length);Array.Copy(Hits,results,count);return count;
  }
 }
 public enum TextureFormat {RGBA32}
 public enum FilterMode {Bilinear}
 public enum TextureWrapMode {Clamp}
 public enum HideFlags {HideAndDontSave}
 public class Texture2D : Object {
  public int width,height;public FilterMode filterMode;public TextureWrapMode wrapMode;
  public Texture2D(int width,int height,TextureFormat format,bool mipChain){this.width=width;this.height=height;}
  public bool LoadImage(byte[] data){
   if(data==null||data.Length<33||data[0]!=137||data[1]!=80||data[2]!=78||data[3]!=71||data[4]!=13||data[5]!=10||data[6]!=26||data[7]!=10||
      data[8]!=0||data[9]!=0||data[10]!=0||data[11]!=13||data[12]!=73||data[13]!=72||data[14]!=68||data[15]!=82)return false;
   width=System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(16,4));
   height=System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(20,4));
   return width>0&&height>0;
  }
 }
 public class Sprite : Object {
  public Rect rect;
  public static Sprite Create(Texture2D texture,Rect rect,Vector2 pivot,float pixelsPerUnit)=>new(){rect=rect};
 }
}
public partial class StartOfRound {public bool inShipPhase=true;public static StartOfRound Instance=new();public int collidersAndRoomMaskAndDefault;}
// #1760 S3: enemyType, IsSpawned, NetworkObjectId and name feed the Surge Guard target rule and log; KillEnemyClientRpc records each call and kills.
public class EnemyType {public bool canDie=true;public string enemyName;}
// isEnemyDead counts reads so a row can see how often the shipped scan walks the spawned list (#1433).
public class EnemyAI {private bool _dead;public int DeadReads;public bool isEnemyDead{get{DeadReads++;return _dead;}set=>_dead=value;}public UnityEngine.Transform transform=new();public string enemyName="Blacksite Soldier";public bool AtSocket,BatteryTarget;
 public EnemyType enemyType=new(){enemyName="Blacksite Soldier"};public string name="";public bool IsSpawned=true;public ulong NetworkObjectId;public int KillCalls;public bool LastKillDestroy;
 public void KillEnemyClientRpc(bool destroy){KillCalls++;LastKillDestroy=destroy;isEnemyDead=true;}}
public class MaskedPlayerEnemy : EnemyAI {public MaskedPlayerEnemy(){enemyName="Masked";enemyType.enemyName="Masked";}}
public class RoundManager {public static RoundManager Instance=new();public List<EnemyAI> SpawnedEnemies=new();}
namespace Y4NGZCompany.ShipSystems.Layout {
 internal sealed partial class ShipSystemsController {public static bool Server{get=>Unity.Netcode.NetworkManager.Singleton.IsServer;set=>Unity.Netcode.NetworkManager.Singleton.IsServer=value;} public bool BatteryBroken;public int Breaks,Warnings,DamageFeedback,SabotageFeedback;public void PlayBatterySabotageFeedback(UnityEngine.Vector3 p,int n,bool c){SabotageFeedback++;}public void PlayBatteryDamageFeedback(bool c){DamageFeedback++;}public void NotifyBatteryCriticalFromServer(){Warnings++;}public void BreakBattery(string r){Breaks++;BatteryBroken=true;_restoreObjectiveActive=true;ClearBatteryRecoveryOutageState();NoteBatteryBreakForRepairRules();BroadcastPowerState();} public bool IsSabotageEligible()=>true;public bool ShipPowerOnline=>_shipPowerOnline; }
}
namespace Y4NGZCompany.ShipSystems.Power {
 internal class BatteryDamageReceiver {internal ExternalBatteryStation Station;}
 internal sealed class ForeignBatteryDamageModifier : IBatteryDamageModifier {public int ModifyDamage(int damage)=>damage;public float ModifyHitInterval(float seconds)=>seconds;}
 internal static class BatterySabotageDirector {internal static bool IsEnemySabotagingAtBattery(EnemyAI e,UnityEngine.Vector3 p,out float d){d=0;return e.AtSocket;}internal static bool IsBatteryTargetActive(EnemyAI e)=>e!=null&&!e.isEnemyDead&&e.BatteryTarget;internal static bool IsBatteryInterruptActive(EnemyAI e)=>false;internal static bool HasSabotageState(EnemyAI e)=>false;internal static void OnRoundReset(bool handBackToVanilla=true){}}
 // #1560 F10: the HUD/monitor warning the linked ResetRunState stops; nothing to stop here.
 internal sealed class BatteryWarningDisplay {internal void Stop(){}}
 internal static class BatteryAssetLoader {internal static bool TryGetLocalRendererBounds(UnityEngine.Transform t,UnityEngine.GameObject g,out UnityEngine.Bounds b){b=new();return true;}}
 internal sealed partial class ExternalBatteryStation {
  internal readonly Y4NGZCompany.ShipSystems.Layout.ShipSystemsController _controller=new();private UnityEngine.GameObject _root=new(),_batteryBody=new();private UnityEngine.Vector3 _socketWorldPosition;
  private UnityEngine.Transform _buildParent;
  internal void TestMount(UnityEngine.Transform shipRoot,UnityEngine.Quaternion rotation){_buildParent=shipRoot;_root.transform.SetParent(shipRoot,false);_root.transform.rotation=rotation;}
  private int _sabotageHits;private float _lastSabotageHitAt;private bool _criticalAnnounced;private readonly List<EnemyAI> _currentSaboteurs=new(),_activeSaboteurs=new();private float _nextMaskedAttackAnimAt;private UnityEngine.Vector3 _sabotageWorldPosition;internal int Required=6;
  internal bool IsSabotageSearchPending {get;set;}
  internal ExternalBatteryStation(){BuildDamageReceiver();} private int GetRequiredSabotageHits()=>Required;
  internal const float HitInterval=1.6f;private void PlaySabotageAnimation(EnemyAI e,bool pose,bool attack){}private static void StopSabotageAnimation(EnemyAI e){}
  private bool IsEnemyAbleToHitBattery(EnemyAI e)=>true;private void TryNudgeEnemyToBattery(EnemyAI e){}private static string GetEnemyName(EnemyAI e)=>e.enemyName;internal void TestTickSabotage()=>TickSabotage();
  internal int TestAccumulatedHits=>_sabotageHits;
  internal void TestSetSocketPosition(UnityEngine.Vector3 socket){_socketWorldPosition=socket;_sabotageWorldPosition=socket;}
  private void DecaySabotageHits(){if(_sabotageHits>0 && UnityEngine.Time.unscaledTime-_lastSabotageHitAt>=25){_sabotageHits=0;_criticalAnnounced=false;}}
  internal void Repair(){_controller.TestRestore();_sabotageHits=0;_criticalAnnounced=false;UpdateDamageReceiver();}
  // The station's Unity tick refreshes this after a host repair; exercise the linked damage receiver without another restore.
  internal void TestTickDamageReceiver()=>UpdateDamageReceiver();
  // #1560 F10: stand-in for the Unity-side ResetStation (ExternalBatteryStation.cs); counts the call and clears durability as it does.
  internal int Resets;internal void ResetStation(){Resets++;_sabotageHits=0;_criticalAnnounced=false;}
 }
}

namespace Y4NGZCompany.Bootstrap { internal static class ShipSystemsBootstrap {internal static Logger Log=new();internal static StringEntry AdditionalBatteryAttackers=new();internal static FloatEntry BatteryHitIntervalSeconds=new(){Value=Y4NGZCompany.ShipSystems.Power.ExternalBatteryStation.HitInterval};internal class FloatEntry {internal float Value;}internal class Logger {internal readonly List<string> Lines=new();internal int WarningCount;internal void LogInfo(string text)=>Lines.Add(text);internal void LogWarning(string text){WarningCount++;Lines.Add(text);}internal void LogDebug(string text){}}internal class StringEntry {internal string Value="";}} }
// #1525 S7c: the shield host and modifier log through Core's ModuleLog; it records into the same lines.
namespace Y4NGZCore.Diagnostics { internal static class ModuleLog {internal static Y4NGZCompany.Bootstrap.ShipSystemsBootstrap.Logger ShipSystems=>Y4NGZCompany.Bootstrap.ShipSystemsBootstrap.Log;} }

public class InteractTrigger {public bool interactable=true;public string disabledHoverTip;}
// The vanilla lever paths the ShipSystems prefixes guard, each prefix run where Harmony runs it (through Instance, as
// Patches' GetController does): LeverAnimation's landed branch (StartMatchLever.cs:52-57) and PullLeverAnim (:68-74),
// PullLever (:198-208), StartGame, which returns off orbit (:210-221), and EndGame (:286-294). EffectsRpcs counts
// PlayLeverPullEffectsServerRpc sends; PlayLeverPullEffectsClientRpc is another player's lever effects reaching this game (:117-123).
public class StartMatchLever {
 public InteractTrigger triggerScript=new();public bool leverHasBeenPulled;public UnityEngine.Animator leverAnimatorObject=new();public StartOfRound playersManager;internal int EffectsRpcs,StartGameCalls;
 private static Y4NGZCompany.ShipSystems.Layout.ShipSystemsController Patched=>Y4NGZCompany.ShipSystems.Layout.ShipSystemsController.Instance;
 public void LeverAnimation(){if(Patched!=null&&!Patched.AllowLeverAnimation(this))return;if(playersManager.shipHasLanded){PullLeverAnim(false);EffectsRpcs++;}}
 private void PullLeverAnim(bool pulled){leverAnimatorObject.SetBool("pullLever",pulled);leverHasBeenPulled=pulled;triggerScript.interactable=false;}
 internal void PlayLeverPullEffectsClientRpc(bool pulled)=>PullLeverAnim(pulled);
 public void PullLever(){if(leverHasBeenPulled)StartGame();else EndGame();}
 public void StartGame(){StartGameCalls++;}
 public void EndGame(){
  if(Patched!=null&&!Patched.AllowLeverEndGame(this))return;
  var local=GameNetworkManager.Instance.localPlayerController;
  if((local.isPlayerDead||playersManager.shipHasLanded)&&!playersManager.shipIsLeaving&&!playersManager.shipLeftAutomatically){triggerScript.interactable=false;playersManager.shipIsLeaving=true;playersManager.EndGameServerRpc((int)local.playerClientId);}
 }
}
// StartOfRound.EndGameServerRpc (:2967-2991) with the ShipSystems prefix: a client's call ends at its send (ServerRpcsSent), the
// host's runs vanilla's gate and EndGameClientRpc. ShipLeaveAutomatically (:2664-2671) with gameOverAnimation's landed lever reset
// (:2710-2723), and ShipLeave (:3015-3022). SceneLever stands in for FindObjectOfType<StartMatchLever>().
public partial class StartOfRound {
 public bool shipLeftAutomatically;public GameNetcodeStuff.PlayerControllerB[] allPlayerScripts;internal StartMatchLever SceneLever;internal int ServerRpcsSent;
 public void EndGameServerRpc(int playerClientId){
  var patched=Y4NGZCompany.ShipSystems.Layout.ShipSystemsController.Instance;if(patched!=null&&!patched.AllowEndGameServerRpc(playerClientId))return;
  if(!Unity.Netcode.NetworkManager.Singleton.IsServer){ServerRpcsSent++;return;}
  if(shipHasLanded&&!shipLeftAutomatically&&(!shipIsLeaving||playerClientId==0)){SceneLever.triggerScript.interactable=false;shipHasLanded=false;EndGameClientRpc(playerClientId);}
 }
 public void EndGameClientRpc(int playerClientId)=>ShipLeave();
 public void ShipLeaveAutomatically(bool leavingOnMidnight=false){
  if(shipLeftAutomatically||shipIsLeaving)return;
  shipLeftAutomatically=true;
  SceneLever.leverHasBeenPulled=false;SceneLever.triggerScript.interactable=false;SceneLever.leverAnimatorObject.SetBool("pullLever",false);ShipLeave();
 }
 private void ShipLeave(){shipHasLanded=false;shipIsLeaving=true;}
}
namespace UnityEngine { public class Animator {private readonly Dictionary<string,bool> _bools=new();public void SetBool(string name,bool value)=>_bools[name]=value;public bool GetBool(string name)=>_bools.TryGetValue(name,out bool value)&&value;} }
public class HangarShipDoor {public bool ButtonsEnabled=true;public void SetDoorButtonsEnabled(bool doorButtonsEnabled){ButtonsEnabled=doorButtonsEnabled;}}
public class TVScript {public bool tvOn;public void TurnOffTVServerRpc(){tvOn=false;}}
namespace Y4NGZCompany.ShipSystems.Layout {
 internal sealed partial class ShipSystemsController {
  private bool? _appliedEmergencyProtocolActive,_appliedEmergencyInteractionLockout;private bool _lastInShipPhase=true,_shipPowerOnline=true;private bool _batteryBroken{get=>BatteryBroken;set=>BatteryBroken=value;}private float _power;
  internal static bool Landed;internal readonly StartMatchLever Lever=new();internal readonly HangarShipDoor Door=new();
  private static bool IsLandedOnMoon()=>Landed;
  // LastBroadcast is what the host would send: the production snapshot taken when the broadcast fires.
  private float GetPowerCapacity()=>100;internal int Broadcasts;internal ShipPowerSnapshot LastBroadcast;private void BroadcastPowerState(){Broadcasts++;LastBroadcast=CapturePowerSnapshot();}
  internal bool? VisualOnline;private void ApplyShipPowerVisualState(bool powerOnline){VisualOnline=powerOnline;}private void LogVerbose(string text){}
  private T FindObjectOfType<T>() where T:class=>typeof(T)==typeof(StartMatchLever)?Lever as T:typeof(T)==typeof(HangarShipDoor)?Door as T:null;
  internal void TestFailureComplete(){BatteryBroken=true;_shipPowerOnline=false;ApplyEmergencyProtocol(true);_batteryFailureServerCoroutine=null;}
  // The host's BreakBattery up to its delayed lockout: broken with power still on, CompleteBatteryBreakAfterSequence pending.
  private object _batteryFailureServerCoroutine;internal void TestBreakStarted(){BatteryBroken=true;_batteryFailureServerCoroutine=new object();}
  internal void TestPhaseTick()=>TrackShipPhaseReset();
  // The lever departure rows: the Harmony prefixes reach the controller through Instance; the host's refusal send is recorded.
  internal static ShipSystemsController Instance;
  private void SendLeverDepartureRefused(ulong clientId){HostWire.Sends.Add($"LeverDepartureRefused:{clientId}");}
  internal void TestLeverDepartureRefused()=>ApplyLeverDepartureRefused();
  internal void TestRestore()=>RestoreBatteryPower(usedApparatus:false);
  // #1560 F10: the Unity-side members the linked ResetRunState touches, and the client's snapshot entry.
  private readonly Y4NGZCompany.ShipSystems.Power.BatteryWarningDisplay _batteryWarnings=new();private readonly Dictionary<ulong,float> _lastPlayerBatteryHit=new();
  private bool? _appliedPowerVisualOnline,_lastReceivedPowerOnline,_lastReceivedBatteryBroken;private float _nextPowerDeltaBroadcastAt,_lastBatteryFeedbackAt;
  private Y4NGZCompany.ShipSystems.Power.ExternalBatteryStation _batteryStation;
  private void StopShipAudio(){}private void ResetBatteryNoiseState(){}private static void InvalidateRestoreItemCandidates(){}private void StopBatteryFailureSequences(){_batteryFailureServerCoroutine=null;}private static void SetShipAlarmAnimation(bool active){}private void MarkPowerDisplayDirty(){}
  internal float Power=>_power;internal bool RestoreObjectiveActive=>_restoreObjectiveActive;internal bool? AppliedEmergency=>_appliedEmergencyProtocolActive;
  internal Y4NGZCompany.ShipSystems.Power.ExternalBatteryStation Station{get=>_batteryStation;set=>_batteryStation=value;}
  internal void TestReceivePowerState(float power,float capacity,bool online,bool broken,bool objective,bool spare,bool freeRepair,bool shockSpent=false)=>ApplyReceivedPowerSnapshot(new ShipPowerSnapshot(power,capacity,online,broken,objective,spare,freeRepair,shockSpent));
  internal ShipPowerSnapshot TestCapturePowerSnapshot()=>CapturePowerSnapshot();
  // #1760 S3: the host broadcast stand-in records the call; the arc (SurgeGuardArc) never runs here.
  internal int BatteryShocks;internal EnemyAI LastShockAttacker;internal UnityEngine.Vector3 LastShockSocket;internal SurgeGuardOutcome LastShockOutcome;
  internal void BroadcastBatteryShock(EnemyAI attacker,UnityEngine.Vector3 socket,SurgeGuardOutcome outcome){BatteryShocks++;LastShockAttacker=attacker;LastShockSocket=socket;LastShockOutcome=outcome;}
 }
}

// #1460 S1 ExteriorPlacement
namespace UnityEngine {
 public partial class BoxCollider { public Bounds bounds=>new(center,size); }
}
public partial class StartOfRound {
 public UnityEngine.BoxCollider shipInnerRoomBounds=new(){center=new(1000,0,1000),size=new(10,10,10)};
}

// #1460 S1 RecoveryAuthority
// Stand-ins for the Unity-side scans, spawns and restore the linked BatteryRecovery partial calls.
// GrabbableObject mirrors UnityEngine.Object's fake null: a destroyed object compares equal to null.
// #1560 B1: vanilla's slot destroy as the linked RestoreItemConsumption drives it (PlayerControllerB.cs:7072-7195). Calls records
// each entry; ServerSide marks the host's copy, which despawns the item (:7191-7194). The host runs the ClientRpc for every
// player but the owner (:7134), and the owner's ServerRpc there sends it straight back (:7082,7112).
namespace GameNetcodeStuff { public class PlayerControllerB {
 public bool isPlayerDead,isPlayerControlled=true,isInHangarShipRoom,isHoldingObject;public int currentItemSlot;public GrabbableObject currentlyHeldObjectServer;public GrabbableObject[] ItemSlots=new GrabbableObject[4];public UnityEngine.Transform transform=new();public ulong actualClientId,playerClientId;
 public bool IsOwner,ServerSide;public readonly List<string> Calls=new();
 public void DestroyItemInSlotAndSync(int s){Calls.Add("AndSync:"+s);if(!IsOwner)return;DestroyItemInSlot(s);DestroyItemInSlotClientRpc(s);}
 public void DestroyItemInSlotClientRpc(int s){Calls.Add("ClientRpc:"+s);HostWire.Sends.Add($"DestroyItemInSlotClientRpc:{actualClientId}:{s}");if(!IsOwner)DestroyItemInSlot(s);}
 public void DestroyItemInSlot(int s){Calls.Add("Local:"+s);var g=ItemSlots[s];if(isHoldingObject){if(currentItemSlot==s){isHoldingObject=false;if(IsOwner)HUDManager.Instance.ClearControlTips();}if(currentlyHeldObjectServer!=null&&currentlyHeldObjectServer==g)currentlyHeldObjectServer=null;}ItemSlots[s]=null;if(ServerSide)g.NetworkObject.Despawn(true);}
} }
// Throws makes Despawn fail the way an NGO exception would, after counting the call.
namespace Unity.Netcode { public class NetworkObject {public bool IsSpawned=true,Throws;public GrabbableObject Item;public int DespawnCalls;public void Despawn(bool destroy=true){DespawnCalls++;if(Throws)throw new InvalidOperationException("despawn failed");IsSpawned=false;}}
 // Server sets the role on the stub manager; the linked production calls Core's real NetworkRole over it.
 public sealed class NetworkManager {public static NetworkManager Singleton=new(){IsListening=true,IsServer=true};public bool IsListening,IsServer;} }
public class GrabbableObject {
 public bool Destroyed,SceneLoaded=true,grabbable=true,isHeld,isHeldByEnemy,deactivated,isInShipRoom,isInElevator,isInFactory=true;public GameNetcodeStuff.PlayerControllerB playerHeldBy;public string name="";public UnityEngine.Transform transform=new(),parentObject;
 public Item itemProperties;public ulong NetworkObjectId;public Unity.Netcode.NetworkObject NetworkObject=new();public UnityEngine.GameObject gameObject=new();public int TipSets;public void SetControlTipsForItem(){TipSets++;}
 public static bool operator ==(GrabbableObject a,GrabbableObject b)=>a is null||a.Destroyed?b is null||b.Destroyed:!(b is null||b.Destroyed)&&ReferenceEquals(a,b);
 public static bool operator !=(GrabbableObject a,GrabbableObject b)=>!(a==b);
 public override bool Equals(object o)=>o is GrabbableObject g&&this==g;public override int GetHashCode()=>base.GetHashCode();
}
public class LungProp : GrabbableObject {}
// BeltBagItem.cs:25: the bag's own list of the items inside it.
public class BeltBagItem : GrabbableObject {public List<GrabbableObject> objectsInBag=new();}
// HUDManager.cs:3144 ClearControlTips, counted; GrabbableObject.SetControlTipsForItem (GrabbableObject.cs:259) counts on the item.
// DisplayTip (HUDManager.cs:3203) records each tip's header.
public class HUDManager {public static HUDManager Instance=new();public int Clears;public readonly List<string> Tips=new();public void ClearControlTips(){Clears++;}
 public void DisplayTip(string headerText,string bodyText,bool isWarning=false,bool useSave=false,string prefsKey="LC_Tip1"){Tips.Add(headerText);}}
public class GameNetworkManager {public static GameNetworkManager Instance=new();public GameNetcodeStuff.PlayerControllerB localPlayerController;}
// The host's reliable sends in order: the restore-item message and vanilla's slot ClientRpc share the channel.
internal static class HostWire {internal static readonly List<string> Sends=new();}
namespace UnityEngine { public class Object {public string name;public HideFlags hideFlags;public static void Destroy(GameObject o){}public static void Destroy(Object o){}} }
namespace Y4NGZCore.Modules { internal static class ModuleDiagnostics {internal static readonly List<string> WarnedKeys=new();internal static bool WarnOnce(string key,string message){WarnedKeys.Add(key);return true;}} }
public partial class StartOfRound {public bool shipIsLeaving,shipHasLanded;}
namespace Y4NGZCompany.ShipSystems.Power {
 // ItemProperties is the registered Item every spawned spare carries; IsSpareBatteryObject is the socket's name match.
 internal static class SpareBatteryItemRegistry {internal static readonly Item ItemProperties=new(){itemName="Spare battery"};internal static bool IsSpareBatteryObject(GrabbableObject item)=>item!=null&&item.name.IndexOf("SpareBattery",StringComparison.OrdinalIgnoreCase)>=0;}
}
namespace Y4NGZCompany.ShipSystems.Layout {
 internal sealed partial class ShipSystemsController {
  internal bool SystemsEnabled=true;
  internal int FuelResets;private void ResetFuelForQuota(){FuelResets++;}
  private bool _restoreObjectiveActive,_restoreUsesSpareBattery,_spareBatterySpawnedForEmergency;private Unity.Netcode.NetworkObject _spawnedSpareBatteryNetworkObject;private float _nextRestoreItemFallbackCheckAt;
  internal bool RestoreUsesSpareBattery=>_restoreUsesSpareBattery;internal Unity.Netcode.NetworkObject SpawnedSpare=>_spawnedSpareBatteryNetworkObject;
  internal bool EmergencyProtocolActive=>_batteryBroken||!_shipPowerOnline;
  internal static GrabbableObject[] WorldItems=Array.Empty<GrabbableObject>();internal static int Scans;
  internal int SpareSpawns,ForcedSpareSpawns,Restores,Despawns;internal bool RestoredWithApparatus,StationBuilt=true;internal UnityEngine.Vector3 Socket;
  private static GrabbableObject[] GetRestoreItemCandidates(bool forceRefresh){Scans++;return WorldItems;}
  private static bool IsApparatusObject(GrabbableObject item)=>item!=null&&item is LungProp;
  private static bool IsInLoadedScene(GrabbableObject item)=>item.SceneLoaded;
  private static bool IsSpawnedObjectAlive(Unity.Netcode.NetworkObject o)=>o!=null&&o.IsSpawned;
  // The tracked spare is the spawned item's own NetworkObject, so a world scan that finds the item despawns the tracked object.
  private bool TrySpawnSpareBatteryFallback(bool forceRefresh){SpareSpawns++;if(forceRefresh)ForcedSpareSpawns++;_spareBatterySpawnedForEmergency=true;var spare=new GrabbableObject{name="LGUShipSystems_SpareBatteryItem",itemProperties=Y4NGZCompany.ShipSystems.Power.SpareBatteryItemRegistry.ItemProperties};spare.NetworkObject.Item=spare;_spawnedSpareBatteryNetworkObject=spare.NetworkObject;return true;}
  private void DespawnTrackedSpareBattery(){Despawns++;if(_spawnedSpareBatteryNetworkObject!=null)_spawnedSpareBatteryNetworkObject.IsSpawned=false;_spawnedSpareBatteryNetworkObject=null;_spareBatterySpawnedForEmergency=false;}
  private void SendRestoreItemConsumed(ulong clientId,int slot,ulong networkObjectId){HostWire.Sends.Add($"RestoreItemConsumed:{clientId}:{slot}:{networkObjectId}");}
  internal GameNetcodeStuff.PlayerControllerB RestoredBy;
  // BatteryLifecycle.cs is not linked: record the handler call and mirror only its lifecycle side effects.
  private void RestoreBatteryPower(bool usedApparatus,GameNetcodeStuff.PlayerControllerB p=null)
  {
   Restores++;RestoredBy=p;RestoredWithApparatus=usedApparatus;
   BatteryBroken=false;_restoreObjectiveActive=false;_restoreUsesSpareBattery=false;
   _spareBatterySpawnedForEmergency=false;_spawnedSpareBatteryNetworkObject=null;_nextRestoreItemFallbackCheckAt=0f;_outageEmergencyApplied=false;
   ClearBatteryRecoveryOutageState();
   _shipPowerOnline=true;
   // Stub mirror, not proof of the unchanged production power floor in BatteryLifecycle.cs.
   _power=UnityEngine.Mathf.Max(_power,GetPowerCapacity()*0.55f);
   // Mirror of the production order: a lockout still pending is released here, by the linked Emergency.cs helper.
   bool lockoutPending=_batteryFailureServerCoroutine!=null;StopBatteryFailureSequences();
   ApplyEmergencyProtocol(false);
   if(lockoutPending)ReleaseLeverAfterOutage(FindObjectOfType<StartMatchLever>());
   BroadcastPowerState();
  }
  internal bool TryGetBatterySocketPosition(out UnityEngine.Vector3 p){p=Socket;return StationBuilt;}
  // Drivers: the immediate half of BreakBattery (broken, objective, per-outage clear/count, item choice) and the server entry points.
  internal void TestBeginOutage(){BatteryBroken=true;_restoreObjectiveActive=true;ClearBatteryRecoveryOutageState();NoteBatteryBreakForRepairRules();EnsureRestoreItemAvailabilityForEmergency();}
  // Legacy item-required rows observe only the second outage, after a first break and restore.
  internal void TestBeginItemRequiredOutage(){BreakBattery("first-break setup");TestRestore();Restores=0;Broadcasts=0;TestBeginOutage();}
  internal void TestTickRestoreItem()=>ServerTickRestoreItemFallback();
  internal void TestRefreshRecoveryActionability()=>RefreshRestoreRecoveryActionability();
  internal void TestRestoreRequest(ulong sender,GameNetcodeStuff.PlayerControllerB p)=>ServerHandleBatteryRestoreRequest(sender,p);
  internal void TestTechnicianRequest(ulong sender,GameNetcodeStuff.PlayerControllerB p)=>ServerHandleTechnicianRepairRequest(sender,p);
  internal bool TestCarrying(GameNetcodeStuff.PlayerControllerB p)=>IsCarryingRestoreItem(p);
  internal void TestConsume(GameNetcodeStuff.PlayerControllerB p,GrabbableObject item)=>ConsumeRestoreItem(p,item);
  internal void TestApplyConsumed(int slot,ulong networkObjectId)=>ApplyRestoreItemConsumedLocal(slot,networkObjectId);
 }
}
