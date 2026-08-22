using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

using Y4NGZCompany.Bootstrap;
namespace Y4NGZCompany.Escalations.BlacksiteRetrieval
{
    internal sealed class BlacksiteEntranceInteraction
    {
        private const float UseRange = 1.45f;
        private const float StoppingDistance = 0.22f;
        private const float ApproachRefreshSeconds = 0.2f;
        private const float AlignSeconds = 0.45f;
        private const float TransferSettleSeconds = 0.55f;
        private const float TaskTimeoutSeconds = 12f;

        private static readonly List<EntranceTeleport> CachedEntrances =
            new List<EntranceTeleport>();
        private static RoundManager _cachedRound;
        private static int _cachedRoundKey = int.MinValue;
        private static bool _cacheBuilt;

        private readonly BlacksiteInteractionCoordinator _coordinator;
        private readonly BlacksiteSoldierAI _soldier;
        private readonly NavMeshAgent _agent;
        private float _nextApproachRefreshAt;

        private sealed class EntranceContext
        {
            internal EntranceTeleport Entrance;
            internal Transform InternalDestination;
            internal string Reason;
            internal bool ExpectedOutside;
        }

        internal BlacksiteEntranceInteraction(
            BlacksiteInteractionCoordinator coordinator,
            BlacksiteSoldierAI soldier,
            NavMeshAgent agent)
        {
            _coordinator = coordinator;
            _soldier = soldier;
            _agent = agent;
            EnsureRoundCache();
        }

        internal static void ResetRoundCache()
        {
            CachedEntrances.Clear();
            _cachedRound = null;
            _cachedRoundKey = int.MinValue;
            _cacheBuilt = false;
        }

        internal static EntranceTeleport FindBestEntrance(
            Vector3 reference,
            bool isEntranceToBuilding,
            int preferredEntranceId,
            bool allowAnyId)
        {
            EnsureRoundCache();
            EntranceTeleport bestPreferred = CachedEntrances
                .Where(entrance => entrance != null
                    && entrance.isActiveAndEnabled
                    && entrance.isEntranceToBuilding == isEntranceToBuilding
                    && (preferredEntranceId == -1
                        ? entrance.entranceId != 0
                        : preferredEntranceId < 0 || entrance.entranceId == preferredEntranceId))
                .OrderBy(entrance => HorizontalDistance(GetEntrancePoint(entrance), reference))
                .FirstOrDefault();
            if (bestPreferred != null || !allowAnyId)
                return bestPreferred;

            return CachedEntrances
                .Where(entrance => entrance != null
                    && entrance.isActiveAndEnabled
                    && entrance.isEntranceToBuilding == isEntranceToBuilding)
                .OrderBy(entrance => HorizontalDistance(GetEntrancePoint(entrance), reference))
                .FirstOrDefault();
        }

        internal bool TryCreateEntranceTask(
            EntranceTeleport entrance,
            Vector3 finalDestination,
            string reason,
            out BlacksiteInteractionTask task)
        {
            task = null;
            if (entrance == null || !TryResolvePair(entrance, out EntranceTeleport exit))
                return false;

            RegisterEntrance(entrance);
            RegisterEntrance(exit);
            EntranceTeleport canonical = entrance.GetInstanceID() <= exit.GetInstanceID()
                ? entrance
                : exit;
            Vector3 threshold = GetEntrancePoint(entrance);
            Vector3 approach = ResolveThresholdApproach(threshold, entrance.transform);
            string taskReason = string.IsNullOrWhiteSpace(reason)
                ? "entrance traversal"
                : reason;
            task = new BlacksiteInteractionTask(
                BlacksiteInteractionKind.Entrance,
                canonical,
                approach,
                finalDestination,
                $"entrance {entrance.entranceId} ({taskReason})")
            {
                AlignPosition = threshold,
                ConfirmPosition = GetEntrancePoint(exit),
                Deadline = Time.time + TaskTimeoutSeconds,
                Context = new EntranceContext
                {
                    Entrance = entrance,
                    InternalDestination = null,
                    Reason = taskReason,
                    ExpectedOutside = !entrance.isEntranceToBuilding
                }
            };
            return true;
        }

        internal bool TryCreateInternalTeleportTask(
            Vector3 linkPosition,
            Transform destination,
            Vector3 finalDestination,
            out BlacksiteInteractionTask task)
        {
            task = null;
            if (destination == null)
                return false;

            Vector3 approach = ResolveThresholdApproach(linkPosition, destination);
            task = new BlacksiteInteractionTask(
                BlacksiteInteractionKind.InternalTeleport,
                destination,
                approach,
                finalDestination,
                $"internal teleport '{destination.name}'")
            {
                AlignPosition = linkPosition,
                ConfirmPosition = destination.position,
                Deadline = Time.time + TaskTimeoutSeconds,
                Context = new EntranceContext
                {
                    Entrance = null,
                    InternalDestination = destination,
                    Reason = "authored internal teleport",
                    ExpectedOutside = _soldier.isOutside
                }
            };
            return true;
        }

        internal BlacksiteInteractionTickResult Tick(
            BlacksiteInteractionTask task,
            out Vector3 issuedDestination)
        {
            issuedDestination = task != null ? task.ApproachPosition : _soldier.transform.position;
            if (task == null || !(task.Context is EntranceContext context))
                return BlacksiteInteractionTickResult.Failed;
            if (_soldier == null || _soldier.IsWorldInteractionInterrupted)
                return BlacksiteInteractionTickResult.Failed;

            if (!_coordinator.TryAcquireReservation(task, out Vector3 queuePosition))
            {
                task.TransitionTo(BlacksiteInteractionPhase.Queued);
                issuedDestination = queuePosition;
                _soldier.IssueRawAgentDestination(queuePosition);
                return BlacksiteInteractionTickResult.Running;
            }

            _coordinator.RenewReservation(task);
            if (task.Phase == BlacksiteInteractionPhase.Reserved
                || task.Phase == BlacksiteInteractionPhase.Queued)
            {
                task.TransitionTo(BlacksiteInteractionPhase.Approach);
            }

            switch (task.Phase)
            {
                case BlacksiteInteractionPhase.Approach:
                    _soldier.OverrideWorldInteractionStoppingDistance(StoppingDistance);
                    issuedDestination = task.ApproachPosition;
                    if (Time.time >= _nextApproachRefreshAt)
                    {
                        _nextApproachRefreshAt = Time.time + ApproachRefreshSeconds;
                        _soldier.IssueRawAgentDestination(task.ApproachPosition);
                    }

                    if (HorizontalDistance(_soldier.transform.position, task.AlignPosition) > UseRange)
                    {
                        if (Time.time >= task.Deadline)
                        {
                            task.TransitionTo(BlacksiteInteractionPhase.Failed);
                            return BlacksiteInteractionTickResult.Failed;
                        }
                        return BlacksiteInteractionTickResult.Running;
                    }

                    _soldier.StopForWorldInteraction(AlignSeconds);
                    _soldier.FaceWorldInteraction(task.AlignPosition);
                    task.TransitionTo(BlacksiteInteractionPhase.Align);
                    return BlacksiteInteractionTickResult.Running;

                case BlacksiteInteractionPhase.Align:
                    _soldier.StopForWorldInteraction(0.12f);
                    _soldier.FaceWorldInteraction(task.AlignPosition);
                    if (!task.GesturePlayed)
                    {
                        task.GesturePlayed = true;
                        _soldier.PlayWorldInteractionGesture();
                    }
                    if (Time.time - task.PhaseStartedAt < AlignSeconds)
                        return BlacksiteInteractionTickResult.Running;
                    task.TransitionTo(BlacksiteInteractionPhase.Perform);
                    return BlacksiteInteractionTickResult.Running;

                case BlacksiteInteractionPhase.Perform:
                    _soldier.StopForWorldInteraction(TransferSettleSeconds);
                    bool transferred = context.Entrance != null
                        ? TransferEntrance(context)
                        : _soldier.TransferThroughInternalTeleportServer(
                            context.InternalDestination,
                            context.Reason);
                    if (!transferred)
                    {
                        task.TransitionTo(BlacksiteInteractionPhase.Failed);
                        return BlacksiteInteractionTickResult.Failed;
                    }

                    task.OperationIssued = true;
                    task.Deadline = Time.time + TransferSettleSeconds + 1f;
                    task.TransitionTo(BlacksiteInteractionPhase.Confirm);
                    issuedDestination = task.ConfirmPosition;
                    return BlacksiteInteractionTickResult.Running;

                case BlacksiteInteractionPhase.Confirm:
                    _soldier.StopForWorldInteraction(0.1f);
                    bool outsideMatches = context.Entrance == null
                        || _soldier.isOutside == context.ExpectedOutside;
                    bool agentReady = _agent != null && _agent.enabled && _agent.isOnNavMesh;
                    if (outsideMatches
                        && agentReady
                        && Time.time - task.PhaseStartedAt >= TransferSettleSeconds)
                    {
                        task.TransitionTo(BlacksiteInteractionPhase.Complete);
                        return BlacksiteInteractionTickResult.Complete;
                    }

                    if (Time.time < task.Deadline)
                        return BlacksiteInteractionTickResult.Running;
                    task.TransitionTo(BlacksiteInteractionPhase.Failed);
                    return BlacksiteInteractionTickResult.Failed;
            }

            return BlacksiteInteractionTickResult.Failed;
        }

        private bool TransferEntrance(EntranceContext context)
        {
            EntranceTeleport entrance = context.Entrance;
            if (entrance == null)
                return false;

            try
            {
                if (entrance.entranceId == 0)
                    entrance.StartOpeningEntrance();
            }
            catch (Exception e)
            {
                ContractsBootstrap.Log?.LogDebug(
                    $"[MoonContracts.Blacksite] Entrance visual-open adapter skipped: {e.Message}");
            }

            return _soldier.TransferThroughEntranceServer(entrance, context.Reason);
        }

        private Vector3 ResolveThresholdApproach(
            Vector3 threshold,
            Transform orientation)
        {
            Vector3 away = _soldier.transform.position - threshold;
            away.y = 0f;
            if (away.sqrMagnitude < 0.01f)
                away = orientation != null ? -orientation.forward : -_soldier.transform.forward;
            away.Normalize();

            float[] offsets = { 0.7f, 1.1f, 1.5f, 2f };
            for (int i = 0; i < offsets.Length; i++)
            {
                Vector3 candidate = threshold + away * offsets[i];
                if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 2.5f, NavMesh.AllAreas))
                    return hit.position;
            }
            return threshold;
        }

        private static void EnsureRoundCache()
        {
            RoundManager round = RoundManager.Instance;
            int roundKey = GetRoundKey();
            if (!ReferenceEquals(round, _cachedRound)
                || roundKey != _cachedRoundKey)
            {
                CachedEntrances.Clear();
                _cachedRound = round;
                _cachedRoundKey = roundKey;
                _cacheBuilt = false;
            }
            if (_cacheBuilt)
                return;

            _cacheBuilt = true;
            EntranceTeleport[] entrances = UnityEngine.Object.FindObjectsOfType<EntranceTeleport>();
            if (entrances == null)
                return;
            for (int i = 0; i < entrances.Length; i++)
                RegisterEntrance(entrances[i]);
        }

        private static int GetRoundKey()
        {
            unchecked
            {
                int seed = StartOfRound.Instance != null
                    ? StartOfRound.Instance.randomMapSeed
                    : 0;
                int scene = UnityEngine.SceneManagement.SceneManager
                    .GetActiveScene()
                    .handle;
                return seed * 397 ^ scene;
            }
        }

        private static void RegisterEntrance(EntranceTeleport entrance)
        {
            if (entrance != null && !CachedEntrances.Contains(entrance))
                CachedEntrances.Add(entrance);
        }

        private static bool TryResolvePair(
            EntranceTeleport entrance,
            out EntranceTeleport exit)
        {
            exit = entrance?.exitScript;
            if (entrance == null)
                return false;
            EnsureRoundCache();
            if (exit == null)
            {
                exit = CachedEntrances.FirstOrDefault(candidate =>
                    candidate != null
                    && candidate != entrance
                    && candidate.entranceId == entrance.entranceId
                    && candidate.isEntranceToBuilding != entrance.isEntranceToBuilding);
            }
            if (exit == null)
                return false;

            entrance.exitScript = exit;
            if (exit.exitScript == null)
                exit.exitScript = entrance;
            return true;
        }

        private static Vector3 GetEntrancePoint(EntranceTeleport entrance)
        {
            if (entrance == null)
                return Vector3.zero;
            return entrance.entrancePoint != null
                ? entrance.entrancePoint.position
                : entrance.transform.position;
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }
    }
}
