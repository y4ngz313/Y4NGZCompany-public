using System;
using System.Collections.Generic;

// Engine/config/optional-plugin boundaries only. The director, camera state, config
// snapshot, mainframe alarm/command owners, stash-code owner and authority probe are
// linked unchanged from production. These stubs do not emulate CSync/NGO transport,
// Unity object lifetime or physics.
namespace UnityEngine
{
    public class Object
    {
        public int GetInstanceID() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);
        public static void DontDestroyOnLoad(Object value) { }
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
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 zero => default;
        public static Vector3 up => new Vector3(0f, 1f, 0f);
        public static Vector3 operator +(Vector3 a, Vector3 b) => new Vector3(a.x + b.x, a.y + b.y, a.z + b.z);
        public static Vector3 operator *(Vector3 a, float b) => new Vector3(a.x * b, a.y * b, a.z * b);
    }
    [AttributeUsage(AttributeTargets.Field)]
    public sealed class SerializeField : Attribute { }
    public static class Time { public static float unscaledTime; public static int frameCount; }
    public static class Mathf
    {
        public static int Max(int a, int b) => Math.Max(a, b);
        public static float Max(float a, float b) => Math.Max(a, b);
        public static int Min(int a, int b) => Math.Min(a, b);
        public static int Clamp(int value, int min, int max) => Math.Clamp(value, min, max);
        public static float Clamp(float value, float min, float max) => Math.Clamp(value, min, max);
        public static float Clamp01(float value) => Clamp(value, 0f, 1f);
        public static int CeilToInt(float value) => (int)Math.Ceiling(value);
        public static int FloorToInt(float value) => (int)Math.Floor(value);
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
    }
    public struct NetworkTime { public double Time; }
    public class NetworkBehaviour : UnityEngine.Component
    {
        public bool IsServer;
        public virtual void OnNetworkSpawn() { }
        public virtual void OnNetworkDespawn() { }
        public virtual void OnDestroy() { }
    }
    public enum NetworkVariableReadPermission { Everyone }
    public enum NetworkVariableWritePermission { Server }
    public sealed class NetworkVariable<T>
    {
        public T Value;
        public NetworkVariable(T value, NetworkVariableReadPermission read, NetworkVariableWritePermission write)
        { Value = value; }
    }
    public struct ServerRpcParams { }
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class ServerRpcAttribute : Attribute { public bool RequireOwnership; }
}
public sealed class StartOfRound
{
    public static StartOfRound Instance;
    public bool IsServer;
    public int randomMapSeed;
    public SelectableLevel currentLevel;
}
public sealed class RoundManager
{
    public static RoundManager Instance;
    public bool IsServer;
    public SelectableLevel currentLevel;
    public DungeonGenerator dungeonGenerator;
}
public sealed class DungeonGenerator { public DungeonGenerator Generator; public DungeonFlow DungeonFlow; }
public sealed class DungeonFlow { public string name; }
public sealed class SelectableLevel { public int levelID; public string PlanetName; }
namespace GameNetcodeStuff { public sealed class PlayerControllerB { } }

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
        public SecurityTestSetting<bool> AllowRemoteHacking = new SecurityTestSetting<bool>(true);
        public SecurityTestSetting<bool> BreakableCameras;
        public SecurityTestSetting<float> CameraHealth;
    }
    public static class SurveillanceBootstrap { public static SecurityTestConfig Config; }
    public sealed class SecurityTestLog { public void LogInfo(string message) { } }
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
        public static SecurityTestSetting<bool> CctvSecurityProtocolEventsEnabled;
        public static SecurityTestSetting<float> CctvSecurityAlarmDurationSeconds, CctvSecurityProtocolBlackoutSeconds,
            CctvSecurityAlarmBlackoutSeconds, CctvSecurityLockdownDrillCooldownSeconds,
            CctvSecurityAlarmLightIntensity, CctvSecurityAlarmAudioVolume, CctvSecurityAlarmCooldownSeconds;
        public static SecurityTestSetting<bool> CctvSecurityAlarmAwarenessPingEnabled, CctvSecurityAlarmAwarenessSecondPingEnabled;
        public static SecurityTestSetting<float> CctvSecurityAlarmAwarenessPingRange, CctvSecurityAlarmAwarenessPingLoudness,
            CctvSecurityAlarmAwarenessSecondPingDelaySeconds;
    }
}
namespace Y4NGZCompany.Core.Compat
{
    public static class ContractsBridge
    {
        public static char RiskTier = '?';
        public static bool ContainmentBreach;
        public static char GetCurrentRiskTierCached() => RiskTier;
        public static char GetCurrentRiskTier() => RiskTier;
        public static bool IsContainmentBreachContractActive() => ContainmentBreach;
    }
}
namespace Y4NGZCompany.Facility.Stash
{
    public sealed class CompanyStashController : UnityEngine.Component { }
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
    public static class MainframeProtocolDirector
    {
        public static void CancelForSecurityDisable() =>
            throw new InvalidOperationException("Passive camera policy must not cancel protocols.");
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
        public static float ResolveLocalDetectionTimeMultiplier() => 1f;
    }
    public static class CctvDetectionProbe
    {
        public static GameNetcodeStuff.PlayerControllerB VisiblePlayer;
        public static bool TryFindVisiblePlayer(CctvSecurityCameraState state,
            out GameNetcodeStuff.PlayerControllerB player, out bool sawLocalPlayer)
        { player = VisiblePlayer; sawLocalPlayer = player != null; return player != null; }
    }
}
