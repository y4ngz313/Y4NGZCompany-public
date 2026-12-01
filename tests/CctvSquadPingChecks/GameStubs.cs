using System;
using System.Collections.Generic;
using UnityEngine;
namespace GameNetcodeStuff { public class PlayerControllerB:MonoBehaviour { public bool isPlayerDead,isPlayerControlled; public ulong actualClientId,playerClientId; public Camera gameplayCamera; } }
public class EnemyAI:MonoBehaviour {}
public class DoorLock:MonoBehaviour {}
public class TerminalAccessibleObject:MonoBehaviour {}
public class EntranceTeleport:MonoBehaviour {}
public class Landmine:MonoBehaviour { public bool hasExploded; }
public class Turret:MonoBehaviour {}
public class SpikeRoofTrap:MonoBehaviour {}
public class StartOfRound { public static StartOfRound Instance; public bool inShipPhase,shipIsLeaving; public int randomMapSeed; public GameNetcodeStuff.PlayerControllerB[] allPlayerScripts; public GameNetcodeStuff.PlayerControllerB localPlayerController=>GameNetworkManager.Instance.localPlayerController; }
public class GameNetworkManager { public static GameNetworkManager Instance; public GameNetcodeStuff.PlayerControllerB localPlayerController; }
namespace Unity.Netcode { public class NetworkManager { public static NetworkManager Singleton; public bool IsServer; public Clock ServerTime=new Clock(); public SpawnList SpawnManager=new SpawnList(); } public class Clock { public double Time; } public class SpawnList { public Dictionary<ulong,NetworkObject> SpawnedObjects=new Dictionary<ulong,NetworkObject>(); } public struct FastBufferWriter { public void WriteValueSafe<T>(in T value){} } public struct FastBufferReader { public void ReadValueSafe<T>(out T value){value=default;} } }
namespace Y4NGZCompany.Core { public static class CctvMessageChannel { public static void WriteString(Unity.Netcode.FastBufferWriter writer,string value){} public static string ReadString(Unity.Netcode.FastBufferReader reader)=>null; } public class CctvMessageChannel<T> { public static CctvMessageChannel<T> Instance; public static ulong Sender=123; public static int Broadcasts; public static T LastBroadcast; readonly Action<T,ulong> server;readonly Action<T> client; public CctvMessageChannel(string name,Action<Unity.Netcode.FastBufferWriter,T> write,Func<Unity.Netcode.FastBufferReader,T> read,Action<T,ulong> onServerReceived,Action<T> onClientReceived){server=onServerReceived;client=onClientReceived;Instance=this;} public void SendServer(T message)=>server(message,Sender); public void SendClients(T message){Broadcasts++;LastBroadcast=message;client(message);} public void Shutdown(){} } }
namespace Y4NGZCompany.Bootstrap { public static class SurveillanceBootstrap { public static LogStub Log=new LogStub(); public static ConfigStub Config=new ConfigStub(); } public class LogStub { public void LogWarning(string text)=>Debug.LogWarning(text); public void LogInfo(string text)=>Debug.Log(text); public void LogDebug(string text)=>Debug.Log(text); } public class ConfigStub { public ValueStub AllowCameraPings=new ValueStub();public float YawClampDeg=80,PitchClampDeg=80; } public class ValueStub { public bool Value=true; } }
namespace Y4NGZCore.Diagnostics { public static class ModuleLog { public static Y4NGZCompany.Bootstrap.LogStub ShipSystems=new Y4NGZCompany.Bootstrap.LogStub(); } }
namespace Y4NGZCompany.Facility.Cameras { public class CCTVCamera:MonoBehaviour { public Camera Cam; public int CameraIndex;public bool IsSecurityBroken,AllowsOperatorRotation=true;public float BaseYawDeg; } public static class QuadCameraAssignment { public static List<CCTVCamera> AllAssignedCameras=new List<CCTVCamera>();public static CCTVCamera GetBoundCamera(int slot)=>AllAssignedCameras.Count==0?null:AllAssignedCameras[0]; } }
namespace Y4NGZCompany.ShipSystems.Surveillance { public static class CCTVMonitorFeedSync { public static bool IsLocalOperator=true,IsFeedCctv=true;public static int OperatorId; } public static class CCTVOperatorStation {public static Transform OperatorPoseAnchor;} public static class CCTVShipSystemsBridge {public static bool IsShipPowerOnline()=>true;} }

namespace Unity.Netcode { public class NetworkObject:UnityEngine.MonoBehaviour { public bool IsSpawned; public ulong NetworkObjectId; } }
public class Item { public bool isScrap; }
public class GrabbableObject:UnityEngine.MonoBehaviour { public Item itemProperties; }
