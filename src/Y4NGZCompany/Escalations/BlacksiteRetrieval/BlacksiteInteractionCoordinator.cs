using System;
using UnityEngine;
using UnityEngine.AI;

using Y4NGZCompany.Bootstrap;
namespace Y4NGZCompany.Escalations.BlacksiteRetrieval
{
    internal sealed class BlacksiteInteractionCoordinator : IDisposable
    {
        private const float ReservationLifetimeSeconds = 2f;
        private const float DestinationClaimLifetimeSeconds = 1.5f;
        private const float SharedDestinationThreshold = 1.1f;
        private const float ObjectiveApproachDistance = 3.4f;

        private static RoundManager _reservationRound;
        private static int _reservationRoundKey = int.MinValue;

        private readonly BlacksiteSoldierAI _soldier;
        private readonly NavMeshAgent _agent;
        private readonly BlacksiteSmartPathingBridge _smartPathing;
        private readonly BlacksiteDoorInteraction _doorInteraction;
        private readonly BlacksiteEntranceInteraction _entranceInteraction;
        private readonly BlacksiteElevatorInteraction _elevatorInteraction;
        private readonly BlacksiteObjectiveInteraction _objectiveInteraction;
        private readonly BlacksiteNavigationWatchdog _watchdog;

        private BlacksiteInteractionTask _activeTask;
        private Vector3 _desiredDestination;
        private bool _hasDesiredDestination;
        private Vector3 _navigationHoldGoal;
        private bool _hasNavigationHoldGoal;
        private Vector3 _lastIssuedDestination;
        private int _lastInteractionTickFrame = -1;
        private bool _disposed;

        internal BlacksiteInteractionCoordinator(
            BlacksiteSoldierAI soldier,
            NavMeshAgent agent)
        {
            _soldier = soldier;
            _agent = agent;
            EnsureRoundRegistry();
            _smartPathing = new BlacksiteSmartPathingBridge();
            _watchdog = new BlacksiteNavigationWatchdog();
            _doorInteraction = new BlacksiteDoorInteraction(this, soldier, agent);
            _entranceInteraction = new BlacksiteEntranceInteraction(this, soldier, agent);
            _elevatorInteraction = new BlacksiteElevatorInteraction(this, soldier, agent);
            _objectiveInteraction = new BlacksiteObjectiveInteraction(this, soldier, agent);
        }

        internal bool HasActiveTask => _activeTask != null && !_activeTask.IsTerminal;
        internal BlacksiteInteractionKind ActiveKind => _activeTask?.Kind ?? BlacksiteInteractionKind.None;
        internal BlacksiteInteractionPhase ActivePhase => _activeTask?.Phase ?? BlacksiteInteractionPhase.None;
        internal string ActiveLabel => _activeTask?.Label ?? string.Empty;
        internal bool IsEntranceTraversalActive => HasActiveTask
            && (ActiveKind == BlacksiteInteractionKind.Entrance
                || ActiveKind == BlacksiteInteractionKind.InternalTeleport);
        // #312 P0.1: the boarding/riding half of an elevator task carries the soldier by hand, so it
        // must tick at frame rate rather than through the destination throttle.
        internal bool IsElevatorRideActive => HasActiveTask
            && ActiveKind == BlacksiteInteractionKind.Elevator
            && BlacksiteElevatorInteraction.IsRideOrBoardActive(_activeTask);
        internal bool IsTraversalActive => IsEntranceTraversalActive || IsElevatorRideActive;
        // #312 P0.4:: committed means the soldier is physically in the cabin (or the car is already
        // moving with him). Nothing outside the elevator task may re-destination him from here.
        internal bool IsCommittedTraversal => HasActiveTask
            && ActiveKind == BlacksiteInteractionKind.Elevator
            && _elevatorInteraction.IsCommittedRide(_activeTask);
        internal bool RideInProgress => IsElevatorRideActive
            || _elevatorInteraction.IsAnimatedFallbackActive;
        internal ulong OwnerToken => _soldier != null && _soldier.NetworkObject != null
            && _soldier.NetworkObject.IsSpawned
                ? _soldier.NetworkObject.NetworkObjectId
                : (ulong)(_soldier != null ? (uint)_soldier.GetInstanceID() : 0U);
        internal ulong SquadId => _soldier != null ? _soldier.SquadId : 0UL;

        internal bool TryHandleDestination(
            Vector3 finalDestination,
            out Vector3 issuedDestination)
        {
            issuedDestination = Vector3.zero;
            if (_disposed || _soldier == null || _agent == null || !_agent.enabled || !_agent.isOnNavMesh)
                return false;

            EnsureRoundRegistry();
            _desiredDestination = finalDestination;
            _hasDesiredDestination = true;

            if (HasActiveTask)
            {
                // #312: a boarding/riding elevator task already ticked at frame rate from the
                // soldier's update, so ticking it again here would advance it twice on think frames.
                if (IsElevatorRideActive && _lastInteractionTickFrame == Time.frameCount)
                {
                    issuedDestination = _lastIssuedDestination;
                    return true;
                }
                return TickActiveTask(out issuedDestination);
            }

            if (_smartPathing.TryGetNextStep(
                    _agent,
                    finalDestination,
                    out BlacksiteSmartPathStep smartStep))
            {
                switch (smartStep.Kind)
                {
                    case BlacksiteSmartPathStepKind.Entrance:
                        if (_entranceInteraction.TryCreateEntranceTask(
                                smartStep.Entrance,
                                finalDestination,
                                "authored smart-path entrance",
                                out _activeTask))
                        {
                            return TickActiveTask(out issuedDestination);
                        }
                        break;
                    case BlacksiteSmartPathStepKind.InternalTeleport:
                        if (_entranceInteraction.TryCreateInternalTeleportTask(
                                smartStep.Position,
                                smartStep.InternalDestination,
                                finalDestination,
                                out _activeTask))
                        {
                            return TickActiveTask(out issuedDestination);
                        }
                        break;
                    case BlacksiteSmartPathStepKind.Elevator:
                        if (_elevatorInteraction.TryCreateSmartElevatorTask(
                                smartStep.ElevatorFloor,
                                smartStep.Position,
                                smartStep.CanActivate,
                                finalDestination,
                                out _activeTask))
                        {
                            return TickActiveTask(out issuedDestination);
                        }
                        break;
                    case BlacksiteSmartPathStepKind.Position:
                        if (HorizontalDistance(
                                _soldier.transform.position,
                                smartStep.Position) <= 1.1f)
                        {
                            _smartPathing.Restart(_agent, finalDestination);
                            break;
                        }
                        issuedDestination = ClaimDestination(smartStep.Position);
                        _soldier.IssueRawAgentDestination(issuedDestination);
                        return true;
                }
            }

            if (_elevatorInteraction.TryCreateNativeMineshaftTask(
                    finalDestination,
                    out _activeTask))
            {
                return TickActiveTask(out issuedDestination);
            }

            if (_elevatorInteraction.TryHandleAnimatedFallback(
                    finalDestination,
                    out issuedDestination,
                    out bool animatedHandled))
            {
                return animatedHandled;
            }

            if (_doorInteraction.TryCreatePathTask(
                    finalDestination,
                    out _activeTask,
                    out bool blockedByLockedDoor,
                    out Vector3 blockedRouteDestination))
            {
                return TickActiveTask(out issuedDestination);
            }

            if (blockedByLockedDoor)
            {
                if (blockedRouteDestination != Vector3.zero)
                {
                    issuedDestination = ClaimDestination(blockedRouteDestination);
                    _soldier.IssueRawAgentDestination(issuedDestination);
                }
                else
                {
                    _soldier.StopForWorldInteraction(0.35f);
                    issuedDestination = _soldier.transform.position;
                }
                return true;
            }

            return false;
        }

        internal bool TryGetMissionObjectiveDestination(
            BlacksiteRetrievalMissionController mission,
            out Vector3 destination)
        {
            destination = Vector3.zero;
            if (_disposed || mission == null || mission.IsTerminal)
                return false;

            if (!_objectiveInteraction.TryResolvePendingObjective(
                    mission,
                    out object target,
                    out BlacksiteInteractionKind kind,
                    out destination))
            {
                return false;
            }

            if (HasActiveTask)
                return _activeTask.Kind == BlacksiteInteractionKind.ContainerOverride
                    || _activeTask.Kind == BlacksiteInteractionKind.CacheOverride;

            if (HorizontalDistance(_soldier.transform.position, destination) <= ObjectiveApproachDistance
                && _objectiveInteraction.TryCreateTask(
                    mission,
                    target,
                    kind,
                    destination,
                    out _activeTask))
            {
                _desiredDestination = destination;
                _hasDesiredDestination = true;
            }

            return true;
        }

        internal void TickActiveInteraction()
        {
            if (_disposed || !HasActiveTask)
                return;

            TickActiveTask(out _lastIssuedDestination);
            _lastInteractionTickFrame = Time.frameCount;
        }

        internal bool TryBeginEntrance(
            EntranceTeleport entrance,
            Vector3 finalDestination,
            string reason)
        {
            if (_disposed || HasActiveTask)
                return false;

            if (!_entranceInteraction.TryCreateEntranceTask(
                    entrance,
                    finalDestination,
                    reason,
                    out _activeTask))
            {
                return false;
            }

            _desiredDestination = finalDestination;
            _hasDesiredDestination = true;
            return true;
        }

        internal void TickNavigation(bool combatActive)
        {
            if (_disposed || !_hasDesiredDestination || _soldier == null || _agent == null)
                return;

            // #312 P1.6: a ride owns the agent -- the carry moves the transform by hand and the path
            // stays reset, so "no path" is the expected state, not a failure. A vertical route also
            // legitimately walks AWAY from the goal (to the lobby, the shaft, the car), so the
            // straight-line progress metric below is meaningless for its whole duration.
            if (RideInProgress)
            {
                _watchdog.Reset(_desiredDestination);
                return;
            }

            // #312 P1.5: structural hold, mirroring BundyAIBase.Navigation.cs:1195-1199. A soldier
            // queued behind the elevator operator or waiting on the car is parked on purpose; the
            // watchdog used to fire LocalRepath/ReconsiderRoute/Interrupt on him every few seconds
            // and destroy the very task he was queued for.
            Vector3 watchdogGoal = _hasNavigationHoldGoal
                ? _navigationHoldGoal
                : _desiredDestination;
            if (_soldier.IsWorldInteractionHoldActive)
            {
                _watchdog.Reset(watchdogGoal);
                return;
            }

            bool animatedFallbackActive = _elevatorInteraction.IsAnimatedFallbackActive;
            bool interactionActive = HasActiveTask || animatedFallbackActive;
            bool intentionalInteractionHold = animatedFallbackActive
                || ActivePhase == BlacksiteInteractionPhase.Queued
                || ActivePhase == BlacksiteInteractionPhase.Align
                || ActivePhase == BlacksiteInteractionPhase.Perform
                || ActivePhase == BlacksiteInteractionPhase.Confirm;
            bool expectedTraversalDisplacement = animatedFallbackActive
                || ActiveKind == BlacksiteInteractionKind.Entrance
                || ActiveKind == BlacksiteInteractionKind.InternalTeleport
                || ActiveKind == BlacksiteInteractionKind.Elevator;
            BlacksiteNavigationWatchdogResult result = _watchdog.Tick(
                _soldier,
                _agent,
                watchdogGoal,
                interactionActive,
                intentionalInteractionHold,
                expectedTraversalDisplacement,
                combatActive);
            switch (result.Action)
            {
                case BlacksiteNavigationWatchdogAction.None:
                    return;
                case BlacksiteNavigationWatchdogAction.LocalRepath:
                    ResetAgentPath();
                    _smartPathing.Restart(_agent, _desiredDestination);
                    break;
                case BlacksiteNavigationWatchdogAction.ReconsiderRoute:
                    Interrupt("navigation watchdog requested route reconsideration");
                    ResetAgentPath();
                    _smartPathing.Restart(_agent, _desiredDestination);
                    break;
                case BlacksiteNavigationWatchdogAction.ForcedDisplacement:
                    Interrupt(result.Reason);
                    ResetAgentPath();
                    _smartPathing.Restart(_agent, _desiredDestination);
                    break;
                case BlacksiteNavigationWatchdogAction.Recovered:
                    Interrupt(result.Reason);
                    TryWarpToRecovery(result.RecoveryPosition);
                    _smartPathing.Restart(_agent, _desiredDestination);
                    break;
                case BlacksiteNavigationWatchdogAction.Failed:
                    ContractsBootstrap.Log?.LogWarning(
                        $"[MoonContracts.Blacksite] Soldier {_soldier.MemberIndex} navigation task failed in bounded time. " +
                        $"goal={_desiredDestination}, interaction={ActiveLabel}, reason={result.Reason}.");
                    break;
            }

            if (result.Action != BlacksiteNavigationWatchdogAction.None)
            {
                ContractsBootstrap.Log?.LogInfo(
                    $"[MoonContracts.Blacksite] Soldier {_soldier.MemberIndex} navigation watchdog: " +
                    $"action={result.Action}, failures={_watchdog.FailedLocalRepaths}, reason={result.Reason}.");
                if (BlacksiteDiagnostics.Enabled)
                {
                    BlacksiteDiagnostics.Log(
                        "Route",
                        $"member={_soldier.MemberIndex}, action={result.Action}, failedRepaths={_watchdog.FailedLocalRepaths}, goal={_desiredDestination}, interaction={ActiveKind}/{ActivePhase}, reason={result.Reason}.");
                }
            }
        }

        // #312 P1.5: an interaction declares both that it is parking the soldier and what he is
        // actually walking to right now (his queue slot, his boarding slot) -- the far-floor final
        // destination is not a goal he can make progress toward while he is waiting for a car.
        internal void NotifyInteractionHold(Vector3 holdGoal, float seconds)
        {
            _navigationHoldGoal = holdGoal;
            _hasNavigationHoldGoal = true;
            if (seconds > 0f)
                _soldier?.HoldWorldInteractionNavigation(seconds);
        }

        private void ClearInteractionHold()
        {
            _hasNavigationHoldGoal = false;
            _navigationHoldGoal = Vector3.zero;
            _soldier?.ReleaseWorldInteractionHold();
        }

        internal void Interrupt(string reason)
        {
            if (_activeTask != null)
            {
                if (_activeTask.Kind == BlacksiteInteractionKind.ContainerOverride
                    || _activeTask.Kind == BlacksiteInteractionKind.CacheOverride)
                {
                    _objectiveInteraction.Interrupt(_activeTask, reason);
                }
                else if (_activeTask.Kind == BlacksiteInteractionKind.Elevator)
                {
                    _elevatorInteraction.Interrupt(_activeTask, reason);
                }

                ReleaseReservation(_activeTask);
                ContractsBootstrap.Log?.LogInfo(
                    $"[MoonContracts.Blacksite] Soldier {_soldier.MemberIndex} interrupted " +
                    $"{_activeTask.Kind} task '{_activeTask.Label}': {reason}.");
                if (BlacksiteDiagnostics.Enabled)
                {
                    BlacksiteDiagnostics.Log(
                        "Interaction",
                        $"member={_soldier.MemberIndex}, kind={_activeTask.Kind}, phase={_activeTask.Phase}, target={_activeTask.Label}, result=interrupted, reason={reason}.");
                }
                _activeTask = null;
            }

            _elevatorInteraction.InterruptAnimatedFallback(reason);
            ClearInteractionHold();
            _soldier.RestoreWorldInteractionNavigation();
            if (_hasDesiredDestination)
                _smartPathing.Restart(_agent, _desiredDestination);
        }

        internal bool TryAcquireReservation(
            BlacksiteInteractionTask task,
            out Vector3 queuePosition)
        {
            queuePosition = task != null ? task.ApproachPosition : _soldier.transform.position;
            if (task == null || task.Target == null)
                return false;

            if (_soldier.TryGetSquadDirector(out BlacksiteSquadDirector director))
            {
                bool acquired = director.TryAcquireInteraction(
                    _soldier,
                    task,
                    OwnerToken,
                    out queuePosition);
                _soldier.ApplyWorldInteractionNavigationPriority(isOperator: acquired);
                return acquired;
            }

            return false;
        }

        internal void RenewReservation(BlacksiteInteractionTask task)
        {
            if (task == null || task.Target == null)
                return;

            if (_soldier.TryGetSquadDirector(out BlacksiteSquadDirector director))
                director.RenewInteraction(task, OwnerToken);
        }

        internal void ReleaseReservation(BlacksiteInteractionTask task)
        {
            if (task == null || task.Target == null)
                return;

            if (_soldier.TryGetSquadDirector(out BlacksiteSquadDirector director))
                director.ReleaseInteraction(task, OwnerToken);
            _soldier.RestoreWorldInteractionNavigation();
        }

        internal Vector3 ClaimDestination(Vector3 destination)
        {
            if (_soldier.TryGetSquadDirector(out BlacksiteSquadDirector director))
                return director.ClaimDestination(_soldier, OwnerToken, destination);
            return destination;
        }

        public void Dispose()
        {
            if (_disposed)
                return;

            Interrupt("coordinator disposed");
            _disposed = true;
            _smartPathing.Dispose();
            _elevatorInteraction.Dispose();
            _watchdog.Clear();
        }

        private bool TickActiveTask(out Vector3 issuedDestination)
        {
            issuedDestination = _soldier.transform.position;
            if (_activeTask == null)
                return false;

            BlacksiteInteractionTickResult result;
            switch (_activeTask.Kind)
            {
                case BlacksiteInteractionKind.Door:
                    result = _doorInteraction.Tick(_activeTask, out issuedDestination);
                    break;
                case BlacksiteInteractionKind.Entrance:
                case BlacksiteInteractionKind.InternalTeleport:
                    result = _entranceInteraction.Tick(_activeTask, out issuedDestination);
                    break;
                case BlacksiteInteractionKind.Elevator:
                    result = _elevatorInteraction.Tick(_activeTask, out issuedDestination);
                    break;
                case BlacksiteInteractionKind.ContainerOverride:
                case BlacksiteInteractionKind.CacheOverride:
                    result = _objectiveInteraction.Tick(_activeTask, out issuedDestination);
                    break;
                default:
                    result = BlacksiteInteractionTickResult.Failed;
                    break;
            }

            if (result == BlacksiteInteractionTickResult.Running)
                return true;

            BlacksiteInteractionTask finished = _activeTask;
            ReleaseReservation(finished);
            _activeTask = null;
            ClearInteractionHold();
            _soldier.RestoreWorldInteractionNavigation();
            if (_hasDesiredDestination)
                _smartPathing.Restart(_agent, _desiredDestination);

            ContractsBootstrap.Log?.LogInfo(
                $"[MoonContracts.Blacksite] Soldier {_soldier.MemberIndex} interaction " +
                $"'{finished.Label}' finished with {result}.");
            if (BlacksiteDiagnostics.Enabled)
            {
                BlacksiteDiagnostics.Log(
                    "Interaction",
                    $"member={_soldier.MemberIndex}, kind={finished.Kind}, phase={finished.Phase}, target={finished.Label}, result={result}.");
            }
            issuedDestination = _soldier.transform.position;
            return true;
        }

        private Vector3 BuildQueuePosition(
            BlacksiteInteractionTask task,
            ulong reservationOwner)
        {
            Vector3 anchor = task.ApproachPosition;
            Vector3 away = _soldier.transform.position - anchor;
            away.y = 0f;
            if (away.sqrMagnitude < 0.01f)
                away = -_soldier.transform.forward;
            away.Normalize();
            Vector3 side = Vector3.Cross(Vector3.up, away);
            int slot = Mathf.Max(0, _soldier.FormationSlot);
            float sideSign = ((slot + _soldier.MemberIndex) & 1) == 0 ? 1f : -1f;
            float back = 2.2f + (slot % 3) * 1.15f;
            float lateral = sideSign * (1.1f + (slot / 3) * 0.65f);
            Vector3 candidate = anchor + away * back + side * lateral;
            if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 4f, NavMesh.AllAreas))
                return hit.position;
            return candidate;
        }

        private void ResetAgentPath()
        {
            if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh)
                return;

            _agent.ResetPath();
            _agent.isStopped = false;
            _soldier.SyncMotionHeldFromAgent(false);
            _soldier.RequestImmediateDestinationRefresh();
        }

        private void TryWarpToRecovery(Vector3 position)
        {
            if (position == Vector3.zero || _agent == null || !_agent.enabled)
                return;

            try
            {
                if (_agent.isOnNavMesh)
                    _agent.ResetPath();
                if (!_agent.Warp(position))
                    return;

                _soldier.transform.position = position;
                _soldier.serverPosition = position;
                _soldier.NotifyTeleported();
                _soldier.RequestImmediateDestinationRefresh();
            }
            catch (Exception e)
            {
                ContractsBootstrap.Log?.LogDebug(
                    $"[MoonContracts.Blacksite] Nearby NavMesh recovery skipped: {e.Message}");
            }
        }

        private static void EnsureRoundRegistry()
        {
            RoundManager round = RoundManager.Instance;
            int roundKey = GetRoundKey();
            if (ReferenceEquals(round, _reservationRound)
                && roundKey == _reservationRoundKey)
                return;

            _reservationRound = round;
            _reservationRoundKey = roundKey;
            BlacksiteEntranceInteraction.ResetRoundCache();
            BlacksiteElevatorInteraction.ResetRoundSessions();
            BlacksiteObjectiveInteraction.ResetRoundProgress();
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
                int level = RoundManager.Instance?.currentLevel != null
                    ? RoundManager.Instance.currentLevel.GetInstanceID()
                    : 0;
                return ((seed * 397) ^ scene) * 397 ^ level;
            }
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }
    }
}
