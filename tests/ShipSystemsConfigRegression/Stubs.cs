using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using BepInEx.Logging;
using Unity.Collections;
using Unity.Netcode;

// Engine/transport stand-ins only. BindConfig, serialization field order, sender validation,
// host/client policy and periodic/initial snapshot decisions are linked production code.
namespace UnityEngine
{
    public static class Time { public static float realtimeSinceStartup; }
}
namespace Unity.Collections
{
    public enum Allocator { Temp }
    public readonly struct FixedString64Bytes
    {
        private readonly string _value;
        public FixedString64Bytes(string value) { _value = value; }
        public static implicit operator FixedString64Bytes(string value) => new FixedString64Bytes(value);
        public override string ToString() => _value;
    }
}
namespace Unity.Netcode
{
    public enum NetworkDelivery { ReliableSequenced }
    // Each manager records what Core's real NamedMessages sent through it; a controller reads the current manager's list.
    public sealed class CustomMessagingManager
    {
        internal readonly List<Y4NGZCompany.ShipSystems.Layout.ShipSystemsController.Message> Sent = new List<Y4NGZCompany.ShipSystems.Layout.ShipSystemsController.Message>();
        public void SendNamedMessageToAll(string messageName, FastBufferWriter messageStream, NetworkDelivery networkDelivery) =>
            Sent.Add(new Y4NGZCompany.ShipSystems.Layout.ShipSystemsController.Message(messageName, null, messageStream.ToArray()));
        public void SendNamedMessage(string messageName, ulong clientId, FastBufferWriter messageStream, NetworkDelivery networkDelivery) =>
            Sent.Add(new Y4NGZCompany.ShipSystems.Layout.ShipSystemsController.Message(messageName, clientId, messageStream.ToArray()));
    }
    public sealed class NetworkManager
    {
        public static NetworkManager Singleton;
        public const ulong ServerClientId = 0;
        public bool IsListening, IsServer, IsClient;
        public CustomMessagingManager CustomMessagingManager = new CustomMessagingManager();
    }
    public struct FastBufferWriter : IDisposable
    {
        private readonly List<object> _values;
        public FastBufferWriter(int capacity, Allocator allocator) { _values = new List<object>(); }
        public void WriteValueSafe<T>(T value) => _values.Add(value);
        public object[] ToArray() => _values.ToArray();
        public void Dispose() { }
    }
    public struct FastBufferReader
    {
        private readonly Queue<object> _values;
        private readonly int _length;
        public FastBufferReader(params object[] values) { _values = new Queue<object>(values); _length = values.Length; }
        // One queued value is one unit; production compares what remains with sizeof(bool), which is 1.
        public int Length => _length;
        public int Position => _length - _values.Count;
        public void ReadValueSafe<T>(out T value) { value = (T)_values.Dequeue(); }
    }
}
namespace Y4NGZCore.Lifecycle
{
    internal static class ModuleHarmonyIds { internal const string ShipSystems = "com.y4ngz.company.shipsystems"; }
    internal enum ModuleTickOrder { ShipSystems }
    internal static class ModuleTickRegistry
    {
        internal static void RegisterTick(string id, ModuleTickOrder order, string owner, Action tick) { }
    }
}
namespace Y4NGZCore.Modules.ShipSystems
{
    internal static class ShipPresentationScopes { internal static Func<bool> FuelSystemEnabledProbe; }
}
namespace Y4NGZCompany.ShipSystems
{
    // Plugin loading is not exercised by this engine-free fixture.
    internal static class ShipSystemsPlugin
    {
        internal const string Guid = Y4NGZCore.Lifecycle.ModuleHarmonyIds.ShipSystems;
        internal const string Version = "1.0.0";
    }
}
namespace Y4NGZCompany.ShipSystems.Fuel
{
    internal static class ShipFuelConfig
    {
        internal static string NormalizeKey(string value) => value.Trim().ToLowerInvariant();
    }
    internal sealed class FuelChute { internal void SetFuelLevel01(float value) { } }
    internal static class FuelLootRegistry { internal static void EnsureRegistered() { } }
    internal static class FuelChuteFurnitureRegistry { internal static void EnsureRegistered() { } }
    internal sealed class FuelChuteGrabPatch { }
    internal static class FuelChuteFurniturePatches { internal static void SubscribeRoundEvents() { } }
    internal sealed class FuelScanDisplayPatch { }
    internal static class MoonFuelOptionalTerminalCompatibility { internal static void Initialize(HarmonyLib.Harmony harmony) { } }
    internal static class MoonsPlusFuelLabelPatch { internal static void Apply(HarmonyLib.Harmony harmony) { } }
}
namespace Y4NGZCompany.ShipSystems.Power
{
    internal static class SpareBatteryItemRegistry { internal static void EnsureRegistered() { } }
    internal sealed class BatteryDamagePatches { }
    internal sealed class BatterySabotageRoutePatches { }
    internal sealed class BatteryNoisePatches { }
    internal static class BatteryFurnitureRegistry { internal static void EnsureRegistered() { } }
    internal static class BatteryFurnitureBuildModePatch { }
}
namespace Y4NGZCompany.ShipSystems.Turret
{
    internal static class TurretConsoleFurnitureRegistry { internal static void EnsureRegistered() { } }
    internal static class TurretConsoleBuildModePatch { }
    internal static class TurretConsoleSpawnPatch { }
    internal static class TurretConsoleInputPatches { }
    // #1760 W15-A: the blast's Harmony class patches EnemyAI, which this fixture does not link.
    internal static class ShipTurretBlastPatches { }
    // #1560 U2: the stock-HUD turret dim driver needs HUDManager and Core's signal, neither of which this fixture links.
    internal static class TurretFocusStockHudFallback { internal static void Tick() { } internal static void Shutdown() { } }
}
namespace Y4NGZCompany.Core
{
    // #1760 D1: the binding only hands the "Special Moons" text to Core's rule. This engine-free fixture
    // has no SelectableLevel, so the rule itself (src/Y4NGZCore/Core/SpecialMoonRule.cs) is covered by
    // the 1760-D1 rows in tests/TerminalCompatibilityRegression.
    internal static class SpecialMoonRule { internal static void Configure(string specialMoonsConfig) { } }
}
namespace Y4NGZCompany.Bootstrap
{
    internal static partial class ShipSystemsBootstrap
    {
        internal static void BindForFixture(ConfigFile config)
        {
            Log = new ManualLogSource("ShipSystemsConfigRegression");
            BindConfig(config);
        }
    }
}
namespace Y4NGZCompany.ShipSystems.Layout
{
    internal sealed class Patches { internal static void SubscribeRoundEvents() { } }
    internal static class ShipSystemsModuleProviders { internal static void EnsureRegistered() { } }
    internal static class ConstellationsModBridge { internal static void InstallPagePatch(HarmonyLib.Harmony harmony) { } }
    internal sealed partial class ShipSystemsController
    {
        internal sealed record Message(string Name, ulong? Target, object[] Payload);
        internal List<Message> Messages => NetworkManager.Singleton.CustomMessagingManager.Sent;
        internal static ShipSystemsController Instance;
        internal static void EnsureInstance() { Instance ??= new ShipSystemsController(); }
        internal void Tick() { }
        internal void Shutdown() { }
        private bool _fuelInitialized;
        private float _fuel = 64f, _replicatedFuelCapacity, _reservedRouteFuel, _nextStateBroadcastAt;
        private string _reservedFuelRouteKey = string.Empty, _currentFuelConstellationKey = string.Empty;
        private (int RouteIndex, int Unused) _reservedFuelRoute = (-1, 0);
        private Fuel.FuelChute _fuelChute;
        private float FuelCapacity => 100f;
        private void EnsureFuelInitialized() { _fuelInitialized = true; }
        private void MarkPowerDisplayDirty() { }
        private void ApplySystemsEnabledState() { }
        private void BroadcastPowerState(ulong? targetClientId = null) => Messages.Add(new Message("power", targetClientId, Array.Empty<object>()));
        internal void Receive(ulong sender, params object[] values) => OnReceiveFuelState(sender, new FastBufferReader(values));
        internal void RequestSnapshot() => RequestInitialState();
        internal void RespondToSnapshot(ulong sender) => OnReceiveStateRequest(sender, new FastBufferReader());
        internal void Periodic() => ServerTickPeriodicState();
        internal void ResetPolicy() => ResetFuelPolicy();
        internal float ReceivedFuel => _fuel;
    }
}
