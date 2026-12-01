using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.ShipSystems.Fuel;
using Y4NGZCompany.ShipSystems.Layout;
using Y4NGZCore.Modules.Net;

// Only environment/input seams live here. Quote construction, affordability, holds,
// landing debit, replication receive, ledger, effect and its removal are linked production.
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
    public sealed class CustomMessagingManager { }
    public sealed class NetworkManager
    {
        public static NetworkManager Singleton;
        public const ulong ServerClientId = 0;
        public bool IsListening = true;
        public bool IsServer = true;
        public bool IsClient = true;
        public CustomMessagingManager CustomMessagingManager = new CustomMessagingManager();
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

    public struct FastBufferWriter : IDisposable
    {
        internal readonly List<object> Values;
        public FastBufferWriter(int size, Allocator allocator) { Values = new List<object>(); }
        public void WriteValueSafe<T>(T value) { Values.Add(value); }
        public void Dispose() { }
    }
}

namespace UnityEngine
{
    public class Object
    {
        public static T FindObjectOfType<T>() where T : class => Terminal.Instance as T;
        public static void Destroy(Object value) => throw new InvalidOperationException("Visual path is outside this fixture.");
    }
    public class MonoBehaviour : Object { }
    public class Transform : Object
    {
        public Vector3 localPosition, localScale;
        public Quaternion localRotation;
        public Transform Find(string name) => throw new InvalidOperationException("Visual path is outside this fixture.");
    }
    public class GameObject : Object
    {
        public Transform transform;
        public void SetActive(bool active) => throw new InvalidOperationException("Visual path is outside this fixture.");
    }
    public class AssetBundle : Object { }
    public struct Quaternion
    {
        public static Quaternion Euler(Vector3 angles) => throw new InvalidOperationException("Visual path is outside this fixture.");
    }
    public static class Time { public static float realtimeSinceStartup, unscaledTime; }
}

public enum LevelWeatherType { None }
public sealed class SelectableLevel
{
    public int levelID;
    // Vanilla stub: Assembly-CSharp/SelectableLevel.cs.
    public bool spawnEnemiesAndScrap = true;
    public string PlanetName, riskLevel;
    public LevelWeatherType currentWeather;
}
public sealed class StartOfRound
{
    public static StartOfRound Instance;
    public int currentLevelID;
    public bool shipHasLanded, travellingToNewLevel, beganLoadingNewLevel, isChallengeFile;
    public bool inShipPhase = true;
    public bool IsServer => NetworkManager.Singleton.IsServer;
    public SelectableLevel[] levels;
    public SelectableLevel currentLevel;
    public Transform elevatorTransform;
}
public sealed class RoundManager
{
    public static RoundManager Instance;
    public bool dungeonIsGenerating;
}

namespace Y4NGZCompany.Bootstrap
{
    internal sealed class Entry<T>
    {
        internal Entry(T value) { Value = value; }
        internal T Value;
    }
    internal sealed class Logger
    {
        internal void LogInfo(string text) { }
        internal void LogWarning(string text) { }
    }
    internal static class ShipSystemsBootstrap
    {
        internal static readonly Entry<bool> Enabled = new Entry<bool>(true);
        internal static readonly Entry<bool> FuelSystemEnabled = new Entry<bool>(true);
        internal static readonly Entry<bool> FuelEfficiencyEnabled = new Entry<bool>(true);
        internal static readonly Entry<float> FuelTankSize = new Entry<float>(100f);
        internal static readonly Entry<float> DefaultConstellationEntryFuelCost = new Entry<float>(50f);
        internal static readonly Entry<float> EmergencyMoonFuelCost = new Entry<float>(0f);
        internal static readonly Entry<string> EmergencyMoonNameContains = new Entry<string>("Experimentation");
        internal static readonly Entry<string> MoonFuelCostByTier = new Entry<string>("B=30,Unknown=30,Company=0");
        internal static readonly Entry<bool> FuelOnlyTravel = new Entry<bool>(false);
        // Stub for src/Y4NGZShipSystems/Bootstrap/ShipSystemsBootstrap.Config.cs.
        internal static readonly Entry<string> TerminalSpecialMoons = new Entry<string>("Gordion, Galetry, Oxyde");
        internal static readonly Logger Log = new Logger();
    }
    internal static class ShipLayoutBootstrap
    {
        internal static readonly RefitRegistrations Registrations = new RefitRegistrations();
    }
    internal static class TerminalBootstrap { internal static readonly Logger Log = new Logger(); }
}


namespace Y4NGZCompany.ShipSystems.Assets
{
    internal static class SidecarBundle
    {
        internal static bool TryLoad(string name, out AssetBundle bundle) => throw new InvalidOperationException("Visual path is outside this fixture.");
        internal static bool TryInstantiate(AssetBundle bundle, string address, Transform parent, out GameObject instance) => throw new InvalidOperationException("Visual path is outside this fixture.");
    }
}

namespace Y4NGZCompany.ShipSystems.Fuel.Economy
{
    // Discovery/config binding is an input boundary, not an alternate fuel implementation.
    // The real resolver determines base prices before the real quote/effect runs.
    internal static class MoonFuelCatalogue
    {
        internal static float EntryCost = 50f;
        internal static float MoonCost = 30f;
        internal static bool Blacklisted;
        private static MoonFuelPriceInputs Inputs(string moon, bool company) => new MoonFuelPriceInputs(
            isCompanyMoon: company,
            isBlacklistedMoon: Blacklisted,
            isEmergencyMoon: ShipFuelConfig.IsEmergencyMoon(moon),
            emergencyMoonCost: ShipSystemsBootstrap.EmergencyMoonFuelCost.Value,
            hasMoonOverride: false, moonOverride: 0f,
            hasConstellationOverride: false, constellationOverride: 0f,
            constellationEntryDefault: EntryCost, tierMoonCost: MoonCost);
        internal static MoonFuelPrice ResolveMoonCost(string moon, string risk, string constellation, bool company) =>
            MoonFuelPriceResolver.ResolveMoonCost(Inputs(moon, company));
        internal static MoonFuelPrice ResolveEntryCost(string moon, string constellation, bool company) =>
            MoonFuelPriceResolver.ResolveEntryCost(Inputs(moon, company));
        internal static bool IsBlacklisted(string moon) => Blacklisted;
    }
}

namespace Y4NGZCompany.ShipSystems.Fuel
{
    internal static class ShipFuelConstellationMap
    {
        internal static readonly Dictionary<int, string> Names = new Dictionary<int, string>();
        internal static bool TryResolveRoute(int route, SelectableLevel level, SelectableLevel[] levels,
            out string key, out string name, out int[] routes)
        {
            bool found = Names.TryGetValue(route, out name);
            key = ShipFuelConfig.NormalizeKey(name);
            routes = found ? new[] { route } : Array.Empty<int>();
            return found;
        }
    }
    internal sealed class FuelChuteController
    {
        internal const float IdleCloseSeconds = 10f;
        internal void SetFuelLevel01(float value) { }
        internal void PlaySwallowLocal(int added, int requested) => throw new InvalidOperationException("Chute presentation is outside this fixture.");
        internal void SetOpenLocal(bool open, bool immediate) => throw new InvalidOperationException("Chute presentation is outside this fixture.");
    }
    internal static class FuelMonitorDisplay { internal static void Shutdown() { } }
}

namespace GameNetcodeStuff { }
namespace Y4NGZCompany.Core.Compat { }
namespace Y4NGZCompany.Facility.Shared { }
namespace Y4NGZCompany.ShipSystems.Power { }
namespace Y4NGZCore.Modules.Environment { }

// Transport boundary: the linked production's sends land on the fixture's controller (FuelWorld keeps
// Instance on it); a send to the server is outside this fixture.
namespace Y4NGZCore.Modules.Net
{
    internal static class NamedMessages
    {
        internal static bool IsServerMessage(ulong senderClientId) => senderClientId == NetworkManager.ServerClientId;
        internal static void SendToAll(string messageName, FastBufferWriter writer) => ShipSystemsController.Instance.RecordSend(messageName, writer);
        internal static void SendToClient(string messageName, ulong targetClientId, FastBufferWriter writer) => ShipSystemsController.Instance.RecordSend(messageName, writer);
        internal static void SendToServer(string messageName, FastBufferWriter writer) => throw new InvalidOperationException("Transport send is outside this fixture.");
    }
}

namespace Y4NGZCompany.ShipSystems.Layout
{
    // Unity command-controller boundary. Ledger, offers, refit wire codec and effect
    // lifecycle are real production; transport and persisted-save loading are not.
    internal sealed class ShipCommandController
    {
        internal static ShipCommandController Instance;
        internal readonly RefitLedger Ledger = new RefitLedger();
        internal int GetUpgradeLevel(ShipUpgradeId id) => Ledger.LevelOf(id);
        internal Action RefreshEffects;
        internal void RefreshUpgradeStateForTerminal() => RefreshEffects();
    }

    internal sealed partial class ShipSystemsController : MonoBehaviour
    {
        internal static ShipSystemsController Instance;
        private float _fuel, _reservedRouteFuel, _replicatedFuelCapacity, _nextStateBroadcastAt;
        private bool _fuelInitialized;
        private ShipFuelRouteRequest _reservedFuelRoute;
        private string _reservedFuelRouteKey = string.Empty, _currentFuelConstellationKey = string.Empty;
        private bool _pendingRouteFuelAuthorization;
        private int _pendingRouteFuelRouteIndex = -1, _pendingRouteFuelPreviousLevelIndex = -1;
        private string _pendingRouteFuelRouteKey = string.Empty;
        private float _power, _lastBatteryFeedbackAt, _fuelChuteIdleCloseAt;
        private bool _batteryBroken, _fuelChuteOpen, _systemsActive, _shipWorldReady, _fuelMonitorStarted;
        private FuelChuteController _fuelChute;
        private BatteryStation _batteryStation;
        private const string MsgFuelChuteFeedback = "feedback", MsgFuelChuteToggleRequest = "toggle", MsgFuelChuteState = "chute";

        internal readonly List<object[]> SentFuelStates = new List<object[]>();
        internal float Fuel { get { EnsureFuelInitialized(); return _fuel; } }
        internal float FuelCapacity => !NetworkRole.IsListeningServer() && HasReceivedFuelState ? Mathf.Max(1f, _replicatedFuelCapacity) : ShipFuelConfig.TankSize;
        internal float ReservedRouteFuel => _reservedRouteFuel;
        internal bool HasReservation => _reservedFuelRouteKey.Length > 0;
        internal bool FuelChuteOpen => _fuelChuteOpen;
        internal bool EmergencyProtocolActive => false;
        internal static void EnsureInstance()
        {
            if (Instance == null) throw new InvalidOperationException("Create the fixture controller before requesting a menu quote.");
        }
        internal void SetFuelInput(float fuel)
        {
            EnsureFuelInitialized();
            _fuel = fuel;
        }
        internal void ReceiveFuelState(ulong sender, object[] state) => OnReceiveFuelState(sender, new FastBufferReader(state));
        internal void RecordSend(string name, FastBufferWriter writer)
        {
            if (name == MsgFuelState) SentFuelStates.Add(writer.Values.ToArray());
        }
        private void MarkPowerDisplayDirty() { }
        private void ApplySystemsEnabledState() { }
        private void BroadcastPowerState(ulong? targetClientId = null) { }
        private void BroadcastFuelRouteDenied(string reason) { }
        private static void LogVerbose(string text) { }
        private float GetPowerCapacity() => 100f;
        private void StopBatteryFailureSequences() { }
        private void SetShipAlarmAnimation(bool active) { }
        private void UnregisterNetworkHandlers() { }
        private void ResetRunState(bool fullPower) { }
        private void AbortFuelChuteStaging(string reason) { }
        private void AbortBatteryFurnitureStaging(string reason) { }
        private sealed class BatteryStation { internal void Destroy() { } }
    }
}
