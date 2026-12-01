using System;
using System.Collections.Generic;
using GameNetcodeStuff;
using UnityEngine;
using UnityEngine.AI;

// Engine, vanilla, controller and bootstrap boundaries only. The real director, eligibility,
// placement math, owner prefixes and contact code decide every result asserted by this fixture.
namespace UnityEngine
{
    public static class Time { public static float realtimeSinceStartup; }
    public static class Random { public static float value => .5f; }
    public sealed class Transform
    {
        public Vector3 position, eulerAngles;
        public string name = "Transform";
        public Transform parent;
        public object[] Components = Array.Empty<object>();
        public bool IsChildOf(Transform parent)
        {
            for (Transform current = this; current != null; current = current.parent)
                if (current == parent) return true;
            return false;
        }
        public void LookAt(Vector3 position) { }
    }
    public sealed class GameObject
    {
        public readonly Transform transform = new Transform();
        public int layer;
    }
    public sealed class Camera { public readonly Transform transform = new Transform(); }
    public sealed class Collider
    {
        public Transform transform;
        public Bounds bounds;
        public readonly GameObject gameObject = new GameObject();
        public Collider() { transform = gameObject.transform; }
        public T GetComponentInParent<T>() where T : class
        {
            for (Transform current = transform; current != null; current = current.parent)
                for (int i = 0; i < current.Components.Length; i++)
                    if (current.Components[i] is T component) return component;
            return null;
        }
    }
    public struct RaycastHit { public Collider collider; public float distance; }
    public enum QueryTriggerInteraction { UseGlobal, Ignore, Collide }

    public static class Physics
    {
        public const int DefaultRaycastLayers = -5;
        public static readonly List<RaycastHit> Hits = new List<RaycastHit>();
        public static RaycastHit[] LastBuffer;
        public static int RaycastCalls;
        public static bool Linecast(Vector3 start, Vector3 end, int mask, QueryTriggerInteraction query) => Hits.Count > 0;
        public static bool Linecast(Vector3 start, Vector3 end, out RaycastHit hit, int mask, QueryTriggerInteraction query)
        {
            hit = default;
            if (Hits.Count == 0) return false;
            hit = Hits[0];
            for (int i = 1; i < Hits.Count; i++)
                if (Hits[i].distance < hit.distance) hit = Hits[i];
            return true;
        }
        public static int RaycastNonAlloc(Vector3 origin, Vector3 direction, RaycastHit[] results,
            float maxDistance, int layerMask, QueryTriggerInteraction query)
        {
            LastBuffer = results;
            RaycastCalls++;
            int count = Math.Min(Hits.Count, results.Length);
            for (int i = 0; i < count; i++)
                results[i] = Hits[i];
            return count;
        }
    }

    public sealed class Animator
    {
        private readonly Dictionary<string, bool> _bools = new Dictionary<string, bool>();
        public bool GetBool(string name) => _bools.TryGetValue(name, out bool value) && value;
        public void SetBool(string name, bool value) => _bools[name] = value;
        public void SetTrigger(string name) { }
        public void ResetTrigger(string name) { }
    }
}

namespace UnityEngine.AI
{
    public enum NavMeshPathStatus { PathComplete, PathPartial, PathInvalid }
    public sealed class NavMeshAgent
    {
        public bool enabled = true, isOnNavMesh = true, isStopped, pathPending, hasPath;
        public float speed;
        public int agentTypeID;
        public NavMeshPathStatus pathStatus;
        public Vector3 destination;
        public int DestinationSubmits;
        public void ResetPath() { destination = Vector3.zero; hasPath = false; }
        public bool SetDestination(Vector3 value) { destination = value; hasPath = true; DestinationSubmits++; return true; }
        public bool Warp(Vector3 value) => true;
    }
}

namespace Unity.Netcode
{
    public sealed class NetworkManager
    {
        public static NetworkManager Singleton;
        public const ulong ServerClientId = 0;
        public bool IsListening, IsServer;
    }
}

namespace GameNetcodeStuff
{
    public sealed class PlayerControllerB
    {
        public bool isPlayerControlled, isPlayerDead, isInHangarShipRoom;
        public string playerUsername;
        public ulong playerClientId;
        public ulong actualClientId;
        public Camera gameplayCamera;
        public readonly Transform transform = new Transform();
    }
}

public sealed class EnemyType { public string enemyName; }
public sealed class AISearchRoutine { public bool inProgress = true; }
public class EnemyAI
{
    private static int _nextId;
    private readonly int _id = ++_nextId;
    public bool isEnemyDead, isOutside = true, IsOwner = true, inSpecialAnimation;
    public bool isInsidePlayerShip;
    // Fixture toggle: SetDestinationToPosition(checkForPath: true) reports no path, so no outside node is reachable.
    public bool CheckedPathsUnreachable;
    public bool moveTowardsDestination, movingTowardsTargetPlayer;
    public float stunNormalizedTimer;
    public int currentBehaviourStateIndex;
    public string name = "Enemy";
    public EnemyType enemyType;
    public PlayerControllerB targetPlayer;
    public Vector3 destination, serverPosition;
    public readonly Transform transform = new Transform();
    public readonly NavMeshAgent agent = new NavMeshAgent();
    public readonly Animator creatureAnimator = new Animator();
    public ulong OwnerClientId;
    // Deliberately distinct from GetInstanceID: snapshots must use NGO identity, not Unity identity.
    public ulong NetworkObjectId => 10000UL + (ulong)_id;
    public int PositionSyncs;
    public int GetInstanceID() => _id;
    public void SyncPositionToClients() { PositionSyncs++; }
    public bool SetDestinationToPosition(Vector3 value, bool checkForPath)
    {
        if (checkForPath && CheckedPathsUnreachable)
            return false;
        destination = value;
        moveTowardsDestination = true;
        return true;
    }
    public void SetMovingTowardsTargetPlayer(PlayerControllerB player)
    {
        targetPlayer = player;
        movingTowardsTargetPlayer = true;
    }
    public void SwitchToBehaviourState(int state) { currentBehaviourStateIndex = state; }
    public void SetEnemyOutside(bool value) { isOutside = value; }
    public void StopSearch(AISearchRoutine search, bool clear = true) { search.inProgress = false; }
    // Vanilla EnemyAI.PlayerIsTargetable's ship gates (EnemyAI.cs:1362-1384): the in-ship opt-out, death, and closed doors' same-side test.
    public bool PlayerIsTargetable(PlayerControllerB player, bool cannotBeInShip = false,
        bool overrideInsideFactoryCheck = false, bool checkForMineshaftStartTile = true)
    {
        if (cannotBeInShip && player.isInHangarShipRoom)
            return false;
        if (player.isPlayerDead)
            return false;
        if (isOutside && StartOfRound.Instance != null && StartOfRound.Instance.hangarDoorsClosed)
            return player.isInHangarShipRoom == isInsidePlayerShip;
        return true;
    }
    public bool CheckLineOfSightForPosition(Vector3 position, float width, int range, float proximity) => true;
    public T GetComponentInChildren<T>() where T : class => null;
}

public sealed class MaskedPlayerEnemy : EnemyAI
{
    public float interestInShipCooldown;
    public readonly AISearchRoutine searchForPlayers = new AISearchRoutine();
    public int SearchStarts;
    public Vector3 SearchStart;
    public Transform stareAtTransform;
    public Vector3 focusOnPosition;
    public float lookAtPositionTimer, verticalLookAngle;
    public bool crouching;
    // Counts owner calls; nulling every peer's stare is the vanilla ClientRpc's job, not the fixture's.
    public int StopLookingCalls;
    public void StopLookingAtTransformServerRpc() { StopLookingCalls++; }
    // Vanilla MaskedPlayerEnemy.TeleportMaskedEnemyAndSync (MaskedPlayerEnemy.cs:374): the owner crosses the entrance to pos.
    public void TeleportMaskedEnemyAndSync(Vector3 pos, bool setOutside)
    {
        if (!IsOwner)
            return;
        transform.position = pos;
        serverPosition = pos;
        SetEnemyOutside(setOutside);
    }
    public void StartSearch(Vector3 position, AISearchRoutine search)
    {
        SearchStarts++;
        SearchStart = position;
        search.inProgress = true;
    }
}
public class MouthDogAI : EnemyAI
{
    public int suspicionLevel;
    public readonly AISearchRoutine roamPlanet = new AISearchRoutine();
}
public sealed class BaboonBirdAI : EnemyAI
{
    public readonly AISearchRoutine scoutingSearchRoutine = new AISearchRoutine();
    public void EnemyGetUpServerRpc() { }
}
public sealed class CrawlerAI : EnemyAI { }
public sealed class AutoParentToShip { }
public sealed class StartOfRound
{
    public static StartOfRound Instance;
    public bool hangarDoorsClosed;
    public int collidersAndRoomMaskAndDefault = 1;
    public Collider shipInnerRoomBounds;
    public PlayerControllerB[] allPlayerScripts = Array.Empty<PlayerControllerB>();
    public readonly Transform elevatorTransform = new Transform();
}
public sealed class RoundManager
{
    public static RoundManager Instance;
    public readonly List<EnemyAI> SpawnedEnemies = new List<EnemyAI>();
    public GameObject[] outsideAINodes = Array.Empty<GameObject>();
    public static Vector3 FindMainEntrancePosition(bool getTeleportPosition, bool isOutside) => Vector3.zero;
    public Vector3 GetNavMeshPosition(Vector3 position) => position;
}

namespace Y4NGZCompany.Bootstrap
{
    internal static class ShipSystemsBootstrap
    {
        internal sealed class Entry<T>
        {
            internal Entry(T value) { Value = value; }
            internal T Value;
        }
        internal sealed class Logger
        {
            internal void LogInfo(string message) { }
            internal void LogWarning(string message) { }
        }
        internal static readonly Logger Log = new Logger();
        internal static readonly Entry<bool> VerboseLogging = new Entry<bool>(false);
        internal static readonly Entry<float> BatterySabotageRadius = new Entry<float>(4.2f);
        internal static readonly Entry<float> BatterySabotageTargetChancePercent = new Entry<float>(100f);
        internal static readonly Entry<float> BatteryDoorClosedRetargetChancePercent = new Entry<float>(.35f);
        internal static readonly Entry<float> BatteryDoorClosedTargetChanceMultiplier = new Entry<float>(2f);
        internal static readonly Entry<float> BatterySabotageInterruptRange = new Entry<float>(5f);
        internal static readonly Entry<float> BatterySabotageReleaseDistance = new Entry<float>(15f);
        internal static readonly Entry<string> AdditionalBatteryAttackers = new Entry<string>(string.Empty);
    }
}

// The director imports this namespace; no fuel policy is used or copied here.
namespace Y4NGZCompany.ShipSystems.Fuel { internal static class FixtureNamespace { } }

namespace Y4NGZCompany.ShipSystems.Layout
{
    internal static class ShipFurnitureUnlockable
    {
        internal const int PlaceableObjectLayer = 26;
    }

    internal sealed class ShipSystemsController
    {
        internal readonly record struct TargetRequest(ulong NetworkObjectId, bool Target);
        internal static ShipSystemsController Instance;
        internal readonly List<TargetRequest> Messages = new List<TargetRequest>();
        internal bool BatteryAvailable = true, BatteryBroken = false, SystemsEnabled = true;
        internal bool BatteryBreakSpentThisRound { get; set; }
        internal bool IsBatterySabotageSearchPending = false;
        internal bool StandAvailable = true;
        internal Vector3 Stand = new Vector3(10f, 0f, 0f);
        internal bool IsBatterySabotageAvailable() => BatteryAvailable;
        internal bool TryGetBatterySabotagePosition(out Vector3 position)
        {
            position = Stand;
            return StandAvailable;
        }
        internal void SendBatteryTargetRequest(ulong networkObjectId, bool target) =>
            Messages.Add(new TargetRequest(networkObjectId, target));
        // The linked director logs through the controller's verbose gate; same gate and prefix as production.
        internal static void LogVerbose(string message)
        {
            if (Y4NGZCompany.Bootstrap.ShipSystemsBootstrap.VerboseLogging != null && Y4NGZCompany.Bootstrap.ShipSystemsBootstrap.VerboseLogging.Value)
                Y4NGZCompany.Bootstrap.ShipSystemsBootstrap.Log.LogInfo("[LGUShipSystems] " + message);
        }
    }
}

namespace Y4NGZCompany.ShipSystems.Power
{
    internal sealed partial class ExternalBatteryStation
    {
        private readonly GameObject _root = new GameObject();
        private readonly Transform _buildParent;
        private readonly Vector3 _socketWorldPosition;
        private readonly Vector3 _sabotageWorldPosition;
        internal ExternalBatteryStation(Vector3 socket, Vector3 stand)
        {
            _socketWorldPosition = socket;
            _buildParent = StartOfRound.Instance.elevatorTransform;
            _sabotageWorldPosition = stand;
        }
    }
}
