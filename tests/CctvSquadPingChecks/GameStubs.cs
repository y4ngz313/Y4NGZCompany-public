using System;
using System.Collections.Generic;
using UnityEngine;
namespace GameNetcodeStuff { public class PlayerControllerB:MonoBehaviour { public bool isPlayerDead,isPlayerControlled; public ulong actualClientId,playerClientId; public Camera gameplayCamera; } }
public class EnemyAI:MonoBehaviour {}
public class DoorLock:MonoBehaviour {}
public class TerminalAccessibleObject:MonoBehaviour {}
public class EntranceTeleport:MonoBehaviour {}
public class Landmine:MonoBehaviour {}
public class StartOfRound { public static StartOfRound Instance; public bool inShipPhase,shipIsLeaving; public int randomMapSeed; public GameNetcodeStuff.PlayerControllerB[] allPlayerScripts; public GameNetcodeStuff.PlayerControllerB localPlayerController=>GameNetworkManager.Instance.localPlayerController; }
public class GameNetworkManager { public static GameNetworkManager Instance; public GameNetcodeStuff.PlayerControllerB localPlayerController; }
namespace Unity.Netcode { public class NetworkManager { public static NetworkManager Singleton; public bool IsServer; public Clock ServerTime=new Clock(); public SpawnList SpawnManager=new SpawnList(); } public class Clock { public double Time; } public class SpawnList { public Dictionary<ulong,NetworkObject> SpawnedObjects=new Dictionary<ulong,NetworkObject>(); } }
namespace LethalNetworkAPI { public class LNetworkMessage<T> { public static LNetworkMessage<T> Instance; public static ulong Sender=123; public static int Broadcasts; Action<T,ulong> server;Action<T> client; public static LNetworkMessage<T> Connect(string name,Action<T,ulong> onServerReceived,Action<T> onClientReceived){return Instance=new LNetworkMessage<T>{server=onServerReceived,client=onClientReceived};} public void SendServer(T message)=>server(message,Sender); public void SendClients(T message){Broadcasts++;client(message);} public void ClearSubscriptions(){} } }
namespace Y4NGZCompany.Bootstrap { public static class SurveillanceBootstrap { public static LogStub Log=new LogStub(); public static ConfigStub Config=new ConfigStub(); } public class LogStub { public void LogWarning(string text)=>Debug.LogWarning(text); public void LogInfo(string text)=>Debug.Log(text); } public class ConfigStub { public ValueStub AllowCameraPings=new ValueStub();public float YawClampDeg=80,PitchClampDeg=80; } public class ValueStub { public bool Value=true; } }
namespace Y4NGZCompany.Facility.Cameras { public class CCTVCamera:MonoBehaviour { public Camera Cam; public int CameraIndex;public bool IsSecurityBroken,AllowsOperatorRotation=true;public float BaseYawDeg; } public static class QuadCameraAssignment { public static List<CCTVCamera> AllAssignedCameras=new List<CCTVCamera>();public static CCTVCamera GetBoundCamera(int slot)=>AllAssignedCameras.Count==0?null:AllAssignedCameras[0]; } }
namespace Y4NGZCompany.ShipSystems.Surveillance { public static class CCTVMonitorFeedSync { public static bool IsLocalOperator=true,IsFeedCctv=true;public static int OperatorId; } public static class CCTVOperatorStation {public static Transform OperatorPoseAnchor;} public static class CCTVShipSystemsBridge {public static bool IsShipPowerOnline()=>true;} public static class CctvCommandTargetBridge {public static bool TryDescribeTarget(Transform transform,out object result){result=null;return false;}} }

namespace Unity.Netcode { public class NetworkObject:UnityEngine.MonoBehaviour { public bool IsSpawned; public ulong NetworkObjectId; } }
public class GrabbableObject:UnityEngine.MonoBehaviour {}
