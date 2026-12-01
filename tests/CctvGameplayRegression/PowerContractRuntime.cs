// Embedded, compiled only with the source-selected production members by PowerContractChecks.
// These are engine/transport/world inputs, not replacements for power, command, or display logic.
using System;
using System.Collections.Generic;
using GameNetcodeStuff;
using UnityEngine;
using Unity.Netcode;
using Y4NGZCompany.Facility.Cameras;

namespace UnityEngine
{
    public class GameObject
    {
        public bool activeInHierarchy = true;
        public readonly Transform transform = new Transform();
        private readonly Dictionary<Type, Component> components = new Dictionary<Type, Component>();
        public void Attach(Component component) { component.gameObject = this; components[component.GetType()] = component; }
        public T Get<T>() where T : Component => components.TryGetValue(typeof(T), out Component value) ? (T)value : null;
    }
    public class Component
    {
        public GameObject gameObject = new GameObject();
        public Transform transform => gameObject.transform;
        public T GetComponent<T>() where T : Component => gameObject.Get<T>();
        public T GetComponentInParent<T>() where T : Component => GetComponent<T>();
        public T GetComponentInChildren<T>() where T : Component => GetComponent<T>();
    }
    public class Transform { public Vector3 position; public Vector3 forward = new Vector3(0, 0, 1); }
    public class Camera : Component { }
    public class MeshRenderer : Component { }
    public class Collider : Component { }
    public class Texture { }
    public struct Color { }
    public struct RaycastHit { public Collider collider; public float distance; public Vector3 point, normal; }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 up => new Vector3(0, 1, 0);
        public float sqrMagnitude => x * x + y * y + z * z;
        public Vector3 normalized => this * (1 / MathF.Sqrt(sqrMagnitude));
        public static Vector3 operator +(Vector3 a, Vector3 b) => new Vector3(a.x + b.x, a.y + b.y, a.z + b.z);
        public static Vector3 operator -(Vector3 a, Vector3 b) => a + -b;
        public static Vector3 operator -(Vector3 a) => new Vector3(-a.x, -a.y, -a.z);
        public static Vector3 operator *(Vector3 a, float b) => new Vector3(a.x * b, a.y * b, a.z * b);
        public static float Distance(Vector3 a, Vector3 b) => MathF.Sqrt((a - b).sqrMagnitude);
        public static float Angle(Vector3 a, Vector3 b) => MathF.Acos(Math.Clamp((a.x * b.x + a.y * b.y + a.z * b.z) /
            MathF.Sqrt(a.sqrMagnitude * b.sqrMagnitude), -1, 1)) * Mathf.Rad2Deg;
    }
    public static class Time { public static float unscaledTime, realtimeSinceStartup; }
    public static class Mathf
    {
        public const float Rad2Deg = 180 / MathF.PI;
        public static float Max(float a, float b) => Math.Max(a, b);
        public static float Min(float a, float b) => Math.Min(a, b);
        public static float Clamp(float value, float min, float max) => Math.Clamp(value, min, max);
        public static float Clamp01(float value) => Clamp(value, 0, 1);
        public static int RoundToInt(float value) => (int)MathF.Round(value);
        public static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);
        public static float Atan2(float y, float x) => MathF.Atan2(y, x);
        public static float Asin(float value) => MathF.Asin(value);
        public static float Abs(float value) => MathF.Abs(value);
        public static float DeltaAngle(float a, float b) => MathF.IEEERemainder(b - a, 360);
    }
}
namespace Unity.Collections { public enum Allocator { Temp } }
namespace Unity.Netcode
{
    public class NetworkObject { public ulong NetworkObjectId; }
    public class SpawnManager { public readonly Dictionary<ulong, NetworkObject> SpawnedObjects = new Dictionary<ulong, NetworkObject>(); }
    public class NetworkManager
    {
        public static NetworkManager Singleton;
        public bool IsServer = true;
        public ulong LocalClientId = 7;
        public readonly SpawnManager SpawnManager = new SpawnManager();
        public readonly CustomMessagingManager CustomMessagingManager = new CustomMessagingManager();
    }
    public class CustomMessagingManager
    {
        public Action<string, FastBufferWriter> Sent;
        public List<object> LastPacket;
        public void SendNamedMessageToAll(string name, FastBufferWriter writer)
        {
            LastPacket = new List<object>(writer.Values);
            Sent?.Invoke(name, writer);
        }
    }
    public struct FastBufferWriter : IDisposable
    {
        public List<object> Values;
        public FastBufferWriter(int size, Unity.Collections.Allocator allocator) { Values = new List<object>(); }
        public void WriteValueSafe<T>(T value) => Values.Add(value);
        public void Dispose() { }
    }
    public struct FastBufferReader
    {
        private readonly Queue<object> values;
        public FastBufferReader(IEnumerable<object> values) { this.values = new Queue<object>(values); }
        public void ReadValueSafe<T>(out T value) { value = (T)values.Dequeue(); }
    }
}
namespace GameNetcodeStuff
{
    public class PlayerControllerB : Component { public ulong actualClientId = 7, playerClientId = 0; public bool isPlayerDead, isPlayerControlled = true; }
}
public class StartOfRound
{
    public static StartOfRound Instance;
    public bool inShipPhase, shipIsLeaving;
    public int randomMapSeed = 123;
    public PlayerControllerB[] allPlayerScripts = { new PlayerControllerB() };
}
public class EnemyAI : Component { }
public class Turret : Component { public bool turretActive = true; }
public class Landmine : Component
{
    public bool Enabled = true;
    public int ToggleCalls;
    public void ToggleMine(bool enabled) { Enabled = enabled; ToggleCalls++; }
}
public class TerminalAccessibleObject : Component
{
    public string objectCode = "a1";
    public bool isBigDoor, isDoorOpen, isPoweredOn = true, inCooldown;
    public float codeAccessCooldownTimer = 5;
    public MeshRenderer[] codeMaterials = { new MeshRenderer() };
    public NetworkObject NetworkObject = new NetworkObject { NetworkObjectId = 42 };
    public int Commands;
    public void SetDoorLocalClient(bool open) { isDoorOpen = open; Commands++; }
    public void CallFunctionFromTerminal() { GetComponent<Turret>().turretActive = false; inCooldown = true; Commands++; }
}
namespace Y4NGZCompany.Bootstrap
{
    public class Setting<T> { public T Value; public Setting(T value) { Value = value; } }
    public class FixtureConfig
    {
        public Setting<bool> AllowTargetScanning = new Setting<bool>(true);
        public float YawClampDeg = 80, PitchClampDeg = 80;
    }
    public class FixtureLog
    {
        public void LogWarning(string message) => throw new InvalidOperationException("Unexpected production warning: " + message);
        public void LogInfo(string message) { }
    }
    public static class SurveillanceBootstrap { public static FixtureConfig Config = new FixtureConfig(); public static FixtureLog Log = new FixtureLog(); }
}
namespace BepInEx.Bootstrap
{
    // Ship Systems is chainloaded for the whole run; the rows vary only its power provider.
    public static class Chainloader
    {
        public static readonly Dictionary<string, object> PluginInfos =
            new Dictionary<string, object> { [Y4NGZCore.Lifecycle.ModuleHarmonyIds.ShipSystems] = null };
    }
}
namespace Y4NGZCompany.Facility.Cameras
{
    public class CCTVCamera { public Camera Cam = new Camera(); public int CameraIndex = 3; public bool IsSecurityBroken, AllowsOperatorRotation; public float BaseYawDeg; }
}
namespace Y4NGZCompany.ShipSystems.Surveillance
{
    public static class QuadCameraAssignment { public static CCTVCamera[] AllAssignedCameras; }
    public static class CCTVMonitorFeedSync { public static int OperatorId; public static bool IsFeedCctv = true; }
    public static class CCTVOperatorStation { public static Transform OperatorPoseAnchor = new Transform(); }
    public static class CctvSquadPing
    {
        public static Collider Target;
        public static bool TryRayHit(Vector3 origin, Vector3 direction, out RaycastHit hit)
        { hit = new RaycastHit { collider = Target, distance = 5 }; return Target != null; }
    }
    static partial class CctvDeviceCommands
    {
        internal static string ExecuteFixture(CctvDeviceCommandMessage request) => Execute(request, 7);
    }
    static partial class MonitorFocus
    {
        private static ContextTarget _contextTarget;
        private static readonly Color OVERLAY_SCAN_RED = default, OVERLAY_ACTIVE_GREEN = default;
        internal static bool ExecuteMine(Landmine mine, string command, out string status)
        { _contextTarget = new ContextTarget { Component = mine, DisplayName = "MINE" }; return TryExecuteCommand(command, out status, out _); }
    }
}
namespace Y4NGZCore.Modules.ShipSystems
{
    public static class ShipUpgradeState
    {
        // Core's provider matches names trimmed and case-insensitively; rows put refits in Owned.
        public static readonly HashSet<string> Owned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public static bool Has(string name) => !string.IsNullOrWhiteSpace(name) && Owned.Contains(name.Trim());
    }
}
// The whole, unmodified ShipSystemsApi is compiled, including unrelated battery
// entry points. Unsupported dependencies throw so they cannot masquerade as exercised logic.
namespace Y4NGZCompany.ShipSystems.Layout
{
    partial class ShipSystemsController
    {
        internal static ShipSystemsController Instance;
        internal bool SystemsEnabled = true, _shipPowerOnline = true, _batteryBroken;
        internal float Power;
        internal bool RestoreObjectiveActive;
        internal string RestoreRecoveryObjectiveText => throw new NotSupportedException();
        internal static bool IsFuelSystemEnabled() => throw new NotSupportedException();
        internal bool IsAnyPlayerHoldingRestoreItem() => throw new NotSupportedException();
    }
}
namespace Y4NGZCompany.ShipSystems.Power
{
    public static class BatterySabotageDirector
    {
        public static bool TryForceBatteryTarget(EnemyAI enemy) => throw new NotSupportedException();
        public static bool IsBatteryTargetActive(EnemyAI enemy) => throw new NotSupportedException();
        public static bool TryGetBatteryDestination(EnemyAI enemy, out Vector3 position) => throw new NotSupportedException();
        public static bool TryGetInterruptTarget(EnemyAI enemy, out PlayerControllerB player) => throw new NotSupportedException();
        public static bool ShouldReleaseInterrupt(EnemyAI enemy, PlayerControllerB player) => throw new NotSupportedException();
        public static void ClearInterrupt(EnemyAI enemy) => throw new NotSupportedException();
    }
}
