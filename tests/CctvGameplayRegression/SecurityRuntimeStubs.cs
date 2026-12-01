using System;
using System.Collections.Generic;

// Engine/config/optional-plugin boundaries only. The director, camera state, config
// snapshot, mainframe alarm/command owners, stash-code owner, authority probe, trip
// director and the mainframe action server path are linked unchanged from production.
// These stubs do not emulate CSync/NGO transport (a ServerRpc or ClientRpc here is a
// direct call), Unity object lifetime or physics.
namespace UnityEngine
{
    public class Object
    {
        public int GetInstanceID() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);
        public static void DontDestroyOnLoad(Object value) { }
        // SpecialMoonRule's drop-off desk probe: no scene, so never a desk.
        public static T FindObjectOfType<T>() where T : Object => null;
    }
    public class Component : Object
    {
        public Transform transform = new Transform();
        public GameObject gameObject = new GameObject("TestComponent");
        public bool isActiveAndEnabled = true;
        public T GetComponent<T>() where T : class => this as T;
        public T GetComponentInParent<T>() where T : class => this as T;
    }
    public class Transform : Object { public Vector3 position; }
    public class GameObject : Object
    {
        public GameObject(string name) { }
        public bool activeInHierarchy = true;
        public T AddComponent<T>() where T : new() => new T();
    }
    [AttributeUsage(AttributeTargets.Field)]
    public sealed class SerializeField : Attribute { }
    public static class Time { public static float unscaledTime; public static int frameCount; }
    public static class Debug
    {
        public static void LogWarning(object message) => Console.Error.WriteLine(message);
    }
}
namespace Unity.Netcode
{
    public sealed class NetworkManager
    {
        public static NetworkManager Singleton;
        public bool IsServer;
        public bool IsListening;
        public NetworkTime ServerTime;
        public ulong LocalClientId;
        public NetworkSpawnManager SpawnManager;
        public Action<ulong> OnClientDisconnectCallback;
    }
    public sealed class NetworkSpawnManager
    {
        public readonly Dictionary<ulong, NetworkObject> SpawnedObjects = new Dictionary<ulong, NetworkObject>();
    }
    public class NetworkObject : UnityEngine.Component { }
    public struct NetworkTime { public double Time; }
    public class NetworkBehaviour : UnityEngine.Component
    {
        public bool IsServer;
        public bool IsSpawned;
        public ulong NetworkObjectId;
        public NetworkManager NetworkManager;
        public virtual void OnNetworkSpawn() { }
        public virtual void OnNetworkDespawn() { }
        public virtual void OnDestroy() { }
    }
    public enum NetworkVariableReadPermission { Everyone }
    public enum NetworkVariableWritePermission { Server }
    public sealed class NetworkVariable<T>
    {
        public delegate void OnValueChangedDelegate(T previousValue, T newValue);
        public OnValueChangedDelegate OnValueChanged;
        public T Value;
        public NetworkVariable(T value, NetworkVariableReadPermission read, NetworkVariableWritePermission write)
        { Value = value; }
    }
    // #1741 Y1: the camera sighting list. Writes counts every list write (Add, RemoveAt, Clear and
    // the indexer set), which NGO turns into a replicated change event, empty Clear included.
    public class NetworkList<T> where T : unmanaged, IEquatable<T>
    {
        private readonly List<T> _items = new List<T>();
        public int Writes;
        public NetworkList(IEnumerable<T> values = null,
            NetworkVariableReadPermission readPerm = NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission writePerm = NetworkVariableWritePermission.Server)
        {
            if (values != null) _items.AddRange(values);
        }
        public int Count => _items.Count;
        public T this[int index]
        {
            get => _items[index];
            set { _items[index] = value; Writes++; }
        }
        public void Add(T item) { _items.Add(item); Writes++; }
        public void RemoveAt(int index) { _items.RemoveAt(index); Writes++; }
        public void Clear() { _items.Clear(); Writes++; }
    }
    public interface IReaderWriter { }
    public interface INetworkSerializable
    {
        void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter;
    }
    public struct BufferSerializer<TReaderWriter> where TReaderWriter : IReaderWriter
    {
        public void SerializeValue(ref int value) { }
        public void SerializeValue(ref float value) { }
        public void SerializeValue(ref bool value) { }
    }
    public struct ServerRpcParams { public ServerRpcReceiveParams Receive; }
    public struct ServerRpcReceiveParams { public ulong SenderClientId; }
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class ServerRpcAttribute : Attribute { public bool RequireOwnership; }
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class ClientRpcAttribute : Attribute { }
    public struct ClientRpcParams { public ClientRpcSendParams Send; }
    public struct ClientRpcSendParams { public IReadOnlyList<ulong> TargetClientIds; }
}
namespace Unity.Collections
{
    public struct FixedString512Bytes
    {
        public const int UTF8MaxLengthInBytes = 509;
        private readonly string _value;
        public FixedString512Bytes(string value) { _value = value; }
        public override string ToString() => _value ?? string.Empty;
    }
}
namespace BepInEx.Configuration
{
    public sealed class ConfigEntry<T>
    {
        public T Value;
        public ConfigEntry(T value) { Value = value; }
    }
}
namespace BepInEx.Bootstrap
{
    public static class Chainloader
    {
        public static readonly Dictionary<string, object> PluginInfos = new Dictionary<string, object>();
    }
}
public sealed class StartOfRound
{
    public static StartOfRound Instance;
    public bool IsServer;
    public bool shipHasLanded;
    public EndOfGameStats gameStats;
    public int randomMapSeed;
    public SelectableLevel currentLevel;
    public SelectableLevel[] levels;
    public GameNetcodeStuff.PlayerControllerB[] allPlayerScripts;
}
public sealed class EndOfGameStats { public int daysSpent; }
public sealed class RoundManager
{
    public static RoundManager Instance;
    public bool IsServer;
    public SelectableLevel currentLevel;
    public DungeonGenerator dungeonGenerator;
}
public sealed class DungeonGenerator { public DungeonGenerator Generator; public DungeonFlow DungeonFlow; }
public sealed class DungeonFlow { public string name; }
// Fixtures default to an ordinary moon for SpecialMoonRule: it spawns, and a null flow list is
// vanilla's default interior.
public sealed class SelectableLevel
{
    public int levelID;
    public string PlanetName;
    public string riskLevel;
    public bool spawnEnemiesAndScrap = true;
    public IntWithRarity[] dungeonFlowTypes;
}
public sealed class IntWithRarity { public int id; public int rarity; }
public sealed class DepositItemsDesk : UnityEngine.Object { }
namespace GameNetcodeStuff
{
    public sealed class PlayerControllerB
    {
        public bool isInsideFactory;
        public bool isPlayerControlled;
        public bool isPlayerDead;
        public ulong playerClientId;
        public ulong actualClientId;
        public UnityEngine.Transform transform = new UnityEngine.Transform();
    }
}

namespace Y4NGZCompany.Bootstrap
{
    public sealed class SecurityTestSetting<T>
    {
        public T Value;
        public SecurityTestSetting(T value) { Value = value; }
    }
    public sealed class SecurityTestConfig
    {
        // Value is the effective synced input, not a simulated client-local override.
        public SecurityTestSetting<bool> AllCamerasPassive = new SecurityTestSetting<bool>(false);
        public SecurityTestSetting<bool> BreakableCameras;
        public SecurityTestSetting<float> CameraHealth;
    }
    public static class SurveillanceBootstrap { public static SecurityTestConfig Config; }
    public sealed class SecurityTestLog
    {
        public readonly List<string> Infos = new List<string>();
        public void LogInfo(string message) => Infos.Add(message);
        public void LogWarning(string message) { }
        public void LogError(string message) { }
    }
    public static class CctvModuleConfig
    {
        public static SecurityTestLog Log;
        public static SecurityTestSetting<bool> MainframeEnabled, CompanyStashesEnabled;
        public static SecurityTestSetting<bool> CctvSecurityEnabled, CctvSecurityEnabledRiskD,
            CctvSecurityEnabledRiskC, CctvSecurityEnabledRiskB, CctvSecurityEnabledRiskA, CctvSecurityEnabledRiskS;
        public static SecurityTestSetting<float> CctvSecurityActiveCameraRatio, CctvSecurityActiveCameraRatioRiskD,
            CctvSecurityActiveCameraRatioRiskC, CctvSecurityActiveCameraRatioRiskB,
            CctvSecurityActiveCameraRatioRiskA, CctvSecurityActiveCameraRatioRiskS;
        public static SecurityTestSetting<int> CctvSecurityActiveCameraMin, CctvSecurityActiveCameraMax;
        public static SecurityTestSetting<float> CctvSecurityRotationSeconds, CctvSecurityDetectionSeconds,
            CctvSecurityDetectionSecondsRiskD, CctvSecurityDetectionSecondsRiskC,
            CctvSecurityDetectionSecondsRiskB, CctvSecurityDetectionSecondsRiskA, CctvSecurityDetectionSecondsRiskS;
        public static SecurityTestSetting<float> CctvSecurityAlarmDurationSeconds, CctvSecurityAlarmBlackoutSeconds,
            CctvSecurityAlarmLightIntensity, CctvSecurityAlarmAudioVolume, CctvSecurityAlarmCooldownSeconds;
        public static SecurityTestSetting<bool> CctvSecurityAlarmAwarenessPingEnabled, CctvSecurityAlarmAwarenessSecondPingEnabled;
        public static SecurityTestSetting<float> CctvSecurityAlarmAwarenessPingRange, CctvSecurityAlarmAwarenessPingLoudness,
            CctvSecurityAlarmAwarenessSecondPingDelaySeconds;
        public static SecurityTestSetting<float> CctvSecurityActiveChanceRiskD, CctvSecurityActiveChanceRiskC,
            CctvSecurityActiveChanceRiskB, CctvSecurityActiveChanceRiskA, CctvSecurityActiveChanceRiskS,
            CctvSecurityActiveChanceRiskUnknown;
        public static SecurityTestSetting<string> CctvSecurityTripResponsesRiskD, CctvSecurityTripResponsesRiskC,
            CctvSecurityTripResponsesRiskB, CctvSecurityTripResponsesRiskA, CctvSecurityTripResponsesRiskS,
            CctvSecurityTripResponsesRiskUnknown;
        public static SecurityTestSetting<float> CctvSecurityHeatGraceSeconds, CctvSecurityHeatDecayDelaySeconds,
            CctvSecurityHeatDecayPerSecond, CctvSecurityMarkDurationSeconds;
        public static SecurityTestSetting<bool> CctvSecurityShutdownClosesSecurityDoors;
        public static SecurityTestSetting<float> MainframeSpawnSuppressMinutes, MainframeScrapScanCooldownSeconds;
        public static BepInEx.Configuration.ConfigEntry<Y4NGZCompany.Facility.Mainframe.MainframeActionDifficulty>
            MainframeActionDifficultyLogin, MainframeActionDifficultyOpenStashes, MainframeActionDifficultySecurityOff,
            MainframeActionDifficultyScrapScan, MainframeActionDifficultyEntranceBeacon, MainframeActionDifficultySpawnSuppress;
    }
}
namespace Y4NGZCompany.Facility.Mainframe
{
    // The world side of the mainframe actions (hazards, scrap, vents, outlines); the action
    // state machine around these calls is the linked MainframeSupport.Actions.cs.
    internal static class MainframeActionEffects
    {
        internal static void DisableHazardsServer() { }
        internal static int TotalFacilityScrapValue() => 0;
        internal static void HoldInsideSpawnsServer(MainframeSupport owner, float minutes) { }
        internal static void ReleaseMainframe(MainframeSupport mainframe) { }
        internal static void PulseScrapOutlines(MainframeSupport owner) { }
        internal static void TickPresentation(MainframeSupport owner, bool beaconOn) { }
    }
}
namespace Y4NGZCompany.Facility.Stash
{
    // No spawned stashes: the mainframe actions see zero locked stashes and no codes to publish.
    public sealed class CompanyStashController : Unity.Netcode.NetworkBehaviour
    {
        public bool IsUnlocked => false;
        internal int AssignedCodeServer => -1;
        internal static int CountLockedSpawned() => 0;
        internal static int UnlockAllFromMainframeServer() => 0;
        internal static void CopySpawnedInSpawnOrder(List<CompanyStashController> into) => into.Clear();
    }
}
namespace Y4NGZCompany.Facility.Security
{
    public sealed class CctvSupportTickDriver { }
    public static class CctvMainEntranceTileRule
    {
        public static void Apply(IReadOnlyList<CctvSecurityCameraState> cameras) { }
        public static void ResetRound() { }
    }
    public static class CctvSecurityCameraRegistry
    {
        public static CctvSecurityCameraState Find(UnityEngine.Component camera) => null;
    }
    // The drill/light owner is not linked; the director's SECURITY OFF edge is observed as a count
    // (SecurityTestRig.Reset clears it).
    public static class MainframeProtocolDirector
    {
        internal static int SecurityDisableCancels;
        public static void CancelForSecurityDisable() => SecurityDisableCancels++;
    }
    public static class CctvSecurityLightPulse { public static void StartPulse(float duration) { } }
    public static class CctvAlarmAwarenessPing
    {
        public static void ResetRound() { }
        public static void Tick(float now) { }
        public static void EmitForAlarmEngage(UnityEngine.Vector3 position, string camera, CctvSecurityConfig config) { }
    }
    public static class CctvSupportApi
    {
        public static float ResolveDetectionTimeMultiplier(GameNetcodeStuff.PlayerControllerB player) => 1f;
    }
    public static class CctvDetectionProbe
    {
        public static GameNetcodeStuff.PlayerControllerB VisiblePlayer;
        public static bool TryFindVisiblePlayer(CctvSecurityCameraState state,
            out GameNetcodeStuff.PlayerControllerB player, out bool sawLocalPlayer)
        { player = VisiblePlayer; sawLocalPlayer = player != null; return player != null; }
    }
    // The ladder's mark rung is the observable of SecurityLadderChecks C6; the mark HUD,
    // radar and enemy pulse behind it are not linked.
    internal static class SecurityMarkService
    {
        internal static readonly List<(ulong PlayerClientId, int HeatTier)> Marks = new List<(ulong, int)>();
        internal static void MarkServer(ulong playerClientId, int heatTier) => Marks.Add((playerClientId, heatTier));
        internal static void ClearServer() { }
    }
    internal static class SecurityShutdownService
    {
        internal static void BeginServer() { }
        internal static void EndServer() { }
    }
}
namespace Y4NGZCompany.Facility.Interior
{
    internal static class InteriorSupportSpawner
    {
        internal static int BuildSecurityLotterySeed() => 1741;
    }
}
