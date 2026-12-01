using System;
using System.Collections.Generic;
using GameNetcodeStuff;
using UnityEngine;
using UnityEngine.AI;

// Only engine/world boundaries. Target ownership, stop-at-stand, pending handback,
// node choice and the vanilla-resume decision run the linked production Director/patches.
namespace UnityEngine
{
    public sealed class Transform { public Vector3 position; public string name = "Transform"; }
    public sealed class Collider { public Bounds bounds; }
    public sealed class GameObject { public readonly Transform transform = new Transform(); }
    public sealed class Camera { public readonly Transform transform = new Transform(); }
    public static class Random { public static float value => .5f; }
}
namespace UnityEngine.AI
{
    public sealed class NavMeshAgent
    {
        public bool enabled = true, isOnNavMesh = true, isStopped;
        public float speed;
        public Vector3 destination;
        public void ResetPath() { destination = Vector3.zero; }
        public bool SetDestination(Vector3 value) { destination = value; return true; }
        public bool Warp(Vector3 value) => true;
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
    public string name = "Masked";
    public EnemyType enemyType;
    public PlayerControllerB targetPlayer;
    public Vector3 destination, serverPosition;
    public readonly Transform transform = new Transform();
    public readonly NavMeshAgent agent = new NavMeshAgent();
    public int GetInstanceID() => _id;
    // #1560: NetworkBehaviour identity the director replicates and validates; unique per stub enemy.
    public ulong NetworkObjectId => (ulong)_id;
    public ulong OwnerClientId;
    public int PositionSyncs;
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
    public bool PlayerIsTargetable(PlayerControllerB player, bool cannotBeInShip = false,
        bool overrideInsideFactoryCheck = false, bool checkForMineshaftStartTile = true) => !player.isPlayerDead;
    public bool CheckLineOfSightForPosition(Vector3 position, float width, int range, float proximity) => true;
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
    public void StopSearch(AISearchRoutine search) { search.inProgress = false; }
    public void StartSearch(Vector3 position, AISearchRoutine search)
    {
        SearchStarts++;
        SearchStart = position;
        search.inProgress = true;
    }
}
public sealed class StartOfRound
{
    public static StartOfRound Instance;
    public bool hangarDoorsClosed;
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
namespace Y4NGZCompany.ShipSystems.Layout
{
    internal sealed partial class ShipSystemsController
    {
        // Independent world inputs: the fixture makes availability false when the host disables.
        // This does not reimplement controller policy; SystemsEnabled is linked FuelReplication code.
        internal bool BatteryAvailable, BatteryBroken, IsBatterySabotageSearchPending;
        internal bool BatteryBreakSpentThisRound { get; set; }
        internal bool IsBatterySabotageAvailable() => BatteryAvailable;
        internal bool TryGetBatterySabotagePosition(out Vector3 position)
        {
            position = Vector3.zero;
            return BatteryAvailable;
        }
        // #1560: a client owner's force/clear request, recorded as the controller would send it.
        internal void SendBatteryTargetRequest(ulong networkObjectId, bool target) =>
            Messages.Add(new Message("LGUShipSystems.BatteryTargetRequest", Unity.Netcode.NetworkManager.ServerClientId,
                new object[] { networkObjectId, target }));
        // The linked director logs through the controller's verbose gate; same gate and prefix as production.
        internal static void LogVerbose(string message)
        {
            if (Y4NGZCompany.Bootstrap.ShipSystemsBootstrap.VerboseLogging != null && Y4NGZCompany.Bootstrap.ShipSystemsBootstrap.VerboseLogging.Value)
                Y4NGZCompany.Bootstrap.ShipSystemsBootstrap.Log.LogInfo("[LGUShipSystems] " + message);
        }
    }
}
