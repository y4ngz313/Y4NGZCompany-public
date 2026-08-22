using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.AI;

using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Escalations._Shared;
using Y4NGZCompany.Facility.Elevators;
namespace Y4NGZCompany.Escalations.BlacksiteRetrieval
{
    internal sealed class BlacksiteElevatorInteraction : IDisposable
    {
        private const string ElevatorInterfaceTypeName =
            "PathfindingLib.API.SmartPathfinding.IElevator";
        private const float InsideButtonMatchDistance = 0.55f;
        private const float CallUseRange = 1.65f;
        private const float BoardUseRange = 1.25f;
        private const float ElevatorStoppingDistance = 0.22f;
        private const float AlignSeconds = 0.4f;
        private const float AssignmentWindowSeconds = 1.5f;
        private const float BoardingTimeoutSeconds = 8f;
        private const float MovementTimeoutSeconds = 22f;
        // #312 P2.9: one budget used to cover both halves of a ride. Waiting for the car is a request
        // that can legitimately be refused (car busy, another squad riding), so a short cap there is
        // right -- it re-elects a route. The RIDE is not: once boarded, CarryActorWithElevator moves
        // the soldier with the cabin every frame and he is safe for as long as the car takes, and a
        // mineshaft shaft traversal is comfortably longer than the call budget. Sharing one cap turned
        // every long shaft into fail -> restore at the boarding floor -> re-elect the same elevator.
        private const float CallWaitMaximumSeconds = 14f;
        private const float RideMaximumSeconds = 60f;
        private const float EarlyCallDistance = 18f;
        private const float BoardForceDistance = 9f;
        private const float BoardStallForceDistance = 14f;
        private const float BoardStallSeconds = 1.25f;
        private const float BoardStallProgressEpsilon = 0.45f;
        private const float ClearPathCheckInterval = 0.25f;
        private const float OperatorPromotionInterval = 0.5f;
        private const float InteractionHoldSeconds = 1.5f;
        private const float SessionLifetimeSeconds = 3f;
        private const int MaximumAssignedMembers = 10;

        private enum ElevatorStage
        {
            Call = 0,
            Board = 1,
            Ride = 2,
            Exit = 3
        }

        private interface IElevatorAdapter
        {
            object Key { get; }
            Transform InsideButton { get; }
            bool DoorsAreOpen { get; }
            object CurrentFloor { get; }
            bool SameFloor(object a, object b);
            bool IsInside(Vector3 position);
            Vector3 GetCallPosition(object floor);
            bool GoToFloor(object floor);
            string GetFloorLabel(object floor);
        }

        private sealed class ElevatorContext
        {
            internal IElevatorAdapter Adapter;
            internal object SourceFloor;
            internal object TargetFloor;
            internal ElevatorStage Stage;
            internal bool CompleteAfterCall;
            internal bool NativeFullRide;
            internal Vector3 FinalDestination;
            internal Vector3 LastInsidePosition;
            internal Vector3 RideOffset;
            internal bool AgentUpdatePosition;
            internal bool AgentStateSaved;
            internal float ExitAllowedAt;
        }

        private sealed class ElevatorSession
        {
            internal IElevatorAdapter Adapter;
            internal ulong SquadId;
            internal ulong OperatorToken;
            internal object RequestedFloor;
            internal bool RideMode;
            internal bool BoardingStarted;
            internal bool CommandIssued;
            internal float AssignmentClosesAt;
            internal float BoardingDeadline;
            internal float MovementDeadline;
            internal float ExpiresAt;
            internal float NextOperatorCheckAt;
            internal readonly HashSet<ulong> Assigned = new HashSet<ulong>();
            internal readonly HashSet<ulong> Boarded = new HashSet<ulong>();
        }

        private sealed class SmartFloorAccessor
        {
            internal PropertyInfo Elevator;
            internal PropertyInfo CallButton;
            internal MethodInfo CallElevator;
        }

        private sealed class SmartElevatorAccessor
        {
            internal PropertyInfo InsideButton;
            internal PropertyInfo DoorsAreOpen;
            internal PropertyInfo CurrentFloor;
            internal MethodInfo IsInside;
        }

        private sealed class SmartElevatorAdapter : IElevatorAdapter
        {
            private readonly object _elevator;
            private readonly SmartElevatorAccessor _elevatorAccessor;
            private bool _disabled;

            internal SmartElevatorAdapter(
                object elevator,
                SmartElevatorAccessor elevatorAccessor)
            {
                _elevator = elevator;
                _elevatorAccessor = elevatorAccessor;
            }

            public object Key => _elevator;
            public Transform InsideButton
            {
                get
                {
                    if (_disabled)
                        return null;
                    try
                    {
                        return _elevatorAccessor.InsideButton.GetValue(_elevator) as Transform;
                    }
                    catch (Exception e)
                    {
                        Disable($"inside-button read: {e.Message}");
                        return null;
                    }
                }
            }
            public bool DoorsAreOpen
            {
                get
                {
                    if (_disabled)
                        return false;
                    try
                    {
                        return _elevatorAccessor.DoorsAreOpen.GetValue(_elevator) is bool value
                            && value;
                    }
                    catch (Exception e)
                    {
                        Disable($"door-state read: {e.Message}");
                        return false;
                    }
                }
            }
            public object CurrentFloor
            {
                get
                {
                    if (_disabled)
                        return null;
                    try
                    {
                        return _elevatorAccessor.CurrentFloor.GetValue(_elevator);
                    }
                    catch (Exception e)
                    {
                        Disable($"current-floor read: {e.Message}");
                        return null;
                    }
                }
            }

            public bool SameFloor(object a, object b)
            {
                return ReferenceEquals(a, b);
            }

            public bool IsInside(Vector3 position)
            {
                if (_disabled)
                    return false;
                try
                {
                    return _elevatorAccessor.IsInside.Invoke(
                        _elevator,
                        new object[] { position }) is bool value && value;
                }
                catch (Exception e)
                {
                    Disable($"cabin-bounds read: {e.Message}");
                    return false;
                }
            }

            public Vector3 GetCallPosition(object floor)
            {
                if (!TryGetSmartFloorAccessor(
                        floor,
                        out SmartFloorAccessor accessor,
                        logFailure: false))
                {
                    return Vector3.zero;
                }
                try
                {
                    Transform button = accessor.CallButton.GetValue(floor) as Transform;
                    return button != null ? button.position : Vector3.zero;
                }
                catch (Exception e)
                {
                    Disable($"call-button read: {e.Message}");
                    return Vector3.zero;
                }
            }

            public bool GoToFloor(object floor)
            {
                if (_disabled
                    || !TryGetSmartFloorAccessor(
                        floor,
                        out SmartFloorAccessor accessor,
                        logFailure: true))
                {
                    return false;
                }
                try
                {
                    accessor.CallElevator.Invoke(floor, Array.Empty<object>());
                    return true;
                }
                catch (Exception e)
                {
                    Disable($"floor command: {e.Message}");
                    return false;
                }
            }

            public string GetFloorLabel(object floor)
            {
                return floor != null ? floor.ToString() : "<none>";
            }

            private void Disable(string reason)
            {
                if (_disabled)
                    return;
                _disabled = true;
                Type type = _elevator?.GetType();
                if (type != null)
                    DisabledSmartElevatorTypes.Add(type);
                LogAdapterFailure(
                    $"{type?.FullName ?? ElevatorInterfaceTypeName} invocation ({reason})");
            }
        }

        private sealed class NativeFloor
        {
            internal bool Bottom;
            internal string Label;
        }

        private sealed class NativeMineshaftAdapter : IElevatorAdapter
        {
            internal readonly MineshaftElevatorController Controller;
            internal readonly NativeFloor Top = new NativeFloor
            {
                Bottom = false,
                Label = "top"
            };
            internal readonly NativeFloor Bottom = new NativeFloor
            {
                Bottom = true,
                Label = "bottom"
            };

            internal NativeMineshaftAdapter(MineshaftElevatorController controller)
            {
                Controller = controller;
            }

            public object Key => Controller;
            public Transform InsideButton => Controller != null
                ? Controller.elevatorInsidePoint
                : null;
            public bool DoorsAreOpen => Controller != null
                && Controller.elevatorFinishedMoving
                && Controller.elevatorDoorOpen;
            public object CurrentFloor
            {
                get
                {
                    if (Controller == null || Controller.elevatorInsidePoint == null)
                        return null;
                    float topDistance = Mathf.Abs(
                        Controller.elevatorInsidePoint.position.y
                        - Controller.elevatorTopPoint.position.y);
                    float bottomDistance = Mathf.Abs(
                        Controller.elevatorInsidePoint.position.y
                        - Controller.elevatorBottomPoint.position.y);
                    return topDistance <= bottomDistance ? (object)Top : Bottom;
                }
            }

            public bool SameFloor(object a, object b)
            {
                return ReferenceEquals(a, b);
            }

            public bool IsInside(Vector3 position)
            {
                if (Controller == null)
                    return false;
                if (Controller.elevatorBounds != null
                    && Controller.elevatorBounds.bounds.Contains(position))
                {
                    return true;
                }
                return Controller.elevatorInsidePoint != null
                    && HorizontalDistance(
                        position,
                        Controller.elevatorInsidePoint.position) <= 1.25f;
            }

            public Vector3 GetCallPosition(object floor)
            {
                if (!(floor is NativeFloor nativeFloor) || Controller == null)
                    return Vector3.zero;
                Transform point = nativeFloor.Bottom
                    ? Controller.elevatorBottomPointDoor ?? Controller.elevatorBottomPoint
                    : Controller.elevatorTopPoint;
                return point != null ? point.position : Vector3.zero;
            }

            public bool GoToFloor(object floor)
            {
                if (!(floor is NativeFloor nativeFloor) || Controller == null)
                    return false;

                try
                {
                    Controller.CallElevatorOnServer(nativeFloor.Bottom);
                    return true;
                }
                catch (Exception e)
                {
                    LogAdapterFailure(
                        $"native mineshaft command ({e.Message})");
                    return false;
                }
            }

            public string GetFloorLabel(object floor)
            {
                return floor is NativeFloor nativeFloor
                    ? nativeFloor.Label
                    : "<none>";
            }

            internal NativeFloor NearestFloor(Vector3 position)
            {
                float topDistance = Mathf.Abs(position.y - Controller.elevatorTopPoint.position.y);
                float bottomDistance = Mathf.Abs(position.y - Controller.elevatorBottomPoint.position.y);
                return topDistance <= bottomDistance ? Top : Bottom;
            }
        }

        private static readonly Dictionary<int, ElevatorSession> Sessions =
            new Dictionary<int, ElevatorSession>();
        private static readonly Dictionary<Type, SmartFloorAccessor> SmartFloorAccessors =
            new Dictionary<Type, SmartFloorAccessor>();
        private static readonly Dictionary<Type, SmartElevatorAccessor> SmartElevatorAccessors =
            new Dictionary<Type, SmartElevatorAccessor>();
        private static readonly HashSet<Type> DisabledSmartFloorTypes = new HashSet<Type>();
        private static readonly HashSet<Type> DisabledSmartElevatorTypes = new HashSet<Type>();
        private static readonly HashSet<string> LoggedAdapterFailures = new HashSet<string>();
        private static readonly Dictionary<int, NativeMineshaftAdapter> NativeAdapters =
            new Dictionary<int, NativeMineshaftAdapter>();
        private static readonly List<int> ExpiredSessionKeys = new List<int>();
        private static readonly List<BlacksiteSoldierAI> ActiveSoldierScratch =
            new List<BlacksiteSoldierAI>();
        private static RoundManager _sessionRound;
        private static int _sessionRoundKey = int.MinValue;
        private static float _nextSessionCleanupAt;
        private static ulong _animatedFallbackOwner;
        private static float _animatedFallbackExpiresAt;

        private readonly BlacksiteInteractionCoordinator _coordinator;
        private readonly BlacksiteSoldierAI _soldier;
        private readonly NavMeshAgent _agent;
        private readonly AnimatedElevatorRideCoordinator _animatedFallback =
            new AnimatedElevatorRideCoordinator();
        private bool _animatedFallbackActive;
        private float _nextApproachRefreshAt;
        private Vector3 _lastBoardApproachDestination;
        private float _lastBoardApproachDistance = float.PositiveInfinity;
        private float _lastBoardApproachProgressAt;
        private NavMeshPath _clearPathScratch;
        private float _nextClearPathCheckAt;
        private bool _lastClearPathResult;

        internal bool IsAnimatedFallbackActive => _animatedFallbackActive;

        internal static bool IsRideOrBoardActive(BlacksiteInteractionTask task)
        {
            return task?.Context is ElevatorContext context
                && (context.Stage == ElevatorStage.Board
                    || context.Stage == ElevatorStage.Ride);
        }

        internal bool IsCommittedRide(BlacksiteInteractionTask task)
        {
            if (!(task?.Context is ElevatorContext context) || context.Adapter == null)
                return false;
            if (context.Stage == ElevatorStage.Ride)
                return true;
            return context.Stage == ElevatorStage.Board
                && _soldier != null
                && context.Adapter.IsInside(_soldier.transform.position);
        }

        internal BlacksiteElevatorInteraction(
            BlacksiteInteractionCoordinator coordinator,
            BlacksiteSoldierAI soldier,
            NavMeshAgent agent)
        {
            _coordinator = coordinator;
            _soldier = soldier;
            _agent = agent;
            EnsureRoundSessions();
        }

        internal static void ResetRoundSessions()
        {
            Sessions.Clear();
            NativeAdapters.Clear();
            _sessionRound = null;
            _sessionRoundKey = int.MinValue;
            _nextSessionCleanupAt = 0f;
            _animatedFallbackOwner = 0UL;
            _animatedFallbackExpiresAt = 0f;
        }

        internal bool TryCreateSmartElevatorTask(
            object elevatorFloor,
            Vector3 linkPosition,
            bool canActivate,
            Vector3 finalDestination,
            out BlacksiteInteractionTask task)
        {
            task = null;
            if (!TryCreateSmartAdapter(elevatorFloor, out SmartElevatorAdapter adapter))
                return false;

            Transform inside = adapter.InsideButton;
            if (inside == null)
                return false;
            bool rideDestination = Vector3.Distance(linkPosition, inside.position)
                <= InsideButtonMatchDistance;
            Vector3 approach = rideDestination
                ? ResolveBoardPosition(adapter, _soldier.MemberIndex)
                : ResolveApproachPosition(
                    adapter.GetCallPosition(elevatorFloor),
                    _soldier.transform.position);
            var context = new ElevatorContext
            {
                Adapter = adapter,
                SourceFloor = rideDestination ? adapter.CurrentFloor : elevatorFloor,
                TargetFloor = elevatorFloor,
                Stage = rideDestination ? ElevatorStage.Board : ElevatorStage.Call,
                CompleteAfterCall = !rideDestination,
                NativeFullRide = false,
                FinalDestination = finalDestination,
                LastInsidePosition = inside.position
            };
            task = new BlacksiteInteractionTask(
                BlacksiteInteractionKind.Elevator,
                adapter.Key,
                approach,
                finalDestination,
                rideDestination
                    ? $"elevator ride to {adapter.GetFloorLabel(elevatorFloor)}"
                    : $"elevator call at {adapter.GetFloorLabel(elevatorFloor)}")
            {
                AlignPosition = rideDestination
                    ? inside.position
                    : adapter.GetCallPosition(elevatorFloor),
                ConfirmPosition = finalDestination,
                Context = context,
                Deadline = Time.time + MovementTimeoutSeconds
            };
            return true;
        }

        internal bool TryCreateNativeMineshaftTask(
            Vector3 finalDestination,
            out BlacksiteInteractionTask task)
        {
            task = null;
            if (_soldier == null
                || _soldier.isOutside
                || Mathf.Abs(finalDestination.y - _soldier.transform.position.y) < 4f)
            {
                return false;
            }

            MineshaftElevatorController controller =
                RoundManager.Instance?.currentMineshaftElevator;
            if (controller == null
                || controller.elevatorTopPoint == null
                || controller.elevatorBottomPoint == null
                || controller.elevatorInsidePoint == null)
            {
                return false;
            }

            // NavMeshAgent.CalculatePath logs "CalculatePolygonPath can only be called on an active
            // agent that has been placed on a NavMesh" when the soldier has been knocked off the
            // mesh. Match the guard BlacksiteDoorInteraction already uses and treat an off-mesh
            // soldier as "no direct path", so the elevator task is still offered.
            bool hasDirectPath = false;
            if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
            {
                var directPath = new NavMeshPath();
                try
                {
                    hasDirectPath = _agent.CalculatePath(finalDestination, directPath)
                        && directPath.status == NavMeshPathStatus.PathComplete;
                }
                catch
                {
                    hasDirectPath = false;
                }
            }

            if (hasDirectPath)
                return false;

            NativeMineshaftAdapter adapter = GetNativeAdapter(controller);
            NativeFloor source = adapter.NearestFloor(_soldier.transform.position);
            NativeFloor target = adapter.NearestFloor(finalDestination);
            if (ReferenceEquals(source, target))
                return false;

            Vector3 callPosition = ResolveApproachPosition(
                adapter.GetCallPosition(source),
                _soldier.transform.position);
            task = new BlacksiteInteractionTask(
                BlacksiteInteractionKind.Elevator,
                adapter.Key,
                callPosition,
                finalDestination,
                $"mineshaft elevator {source.Label}-to-{target.Label}")
            {
                AlignPosition = adapter.GetCallPosition(source),
                ConfirmPosition = finalDestination,
                Context = new ElevatorContext
                {
                    Adapter = adapter,
                    SourceFloor = source,
                    TargetFloor = target,
                    Stage = ElevatorStage.Call,
                    CompleteAfterCall = false,
                    NativeFullRide = true,
                    FinalDestination = finalDestination,
                    LastInsidePosition = adapter.InsideButton.position
                },
                Deadline = Time.time + MovementTimeoutSeconds * 2f
            };
            return true;
        }

        internal BlacksiteInteractionTickResult Tick(
            BlacksiteInteractionTask task,
            out Vector3 issuedDestination)
        {
            issuedDestination = task != null ? task.ApproachPosition : _soldier.transform.position;
            if (task == null || !(task.Context is ElevatorContext context)
                || context.Adapter == null || context.Adapter.Key == null)
            {
                return BlacksiteInteractionTickResult.Failed;
            }
            if (_soldier == null || _soldier.IsWorldInteractionInterrupted)
            {
                Interrupt(task, "operator interrupted");
                return BlacksiteInteractionTickResult.Failed;
            }

            EnsureRoundSessions();
            CleanupSessions();
            ElevatorSession session = GetOrCreateSession(context);
            if (session == null)
            {
                task.TransitionTo(BlacksiteInteractionPhase.Queued);
                issuedDestination = BuildElevatorQueuePosition(task.ApproachPosition);
                _soldier.IssueRawAgentDestination(issuedDestination);
                _coordinator.NotifyInteractionHold(issuedDestination, InteractionHoldSeconds);
                return BlacksiteInteractionTickResult.Running;
            }

            session.ExpiresAt = Time.time + SessionLifetimeSeconds;
            session.Assigned.Add(_coordinator.OwnerToken);
            PromoteOperatorIfNeeded(session);
            bool isOperator = session.OperatorToken == _coordinator.OwnerToken;
            _soldier.ApplyWorldInteractionNavigationPriority(isOperator);

            switch (context.Stage)
            {
                case ElevatorStage.Call:
                    return TickCall(
                        task,
                        context,
                        session,
                        isOperator,
                        out issuedDestination);
                case ElevatorStage.Board:
                    return TickBoard(
                        task,
                        context,
                        session,
                        isOperator,
                        out issuedDestination);
                case ElevatorStage.Ride:
                    return TickRide(
                        task,
                        context,
                        session,
                        out issuedDestination);
                case ElevatorStage.Exit:
                    return TickExit(
                        task,
                        context,
                        session,
                        out issuedDestination);
            }

            return BlacksiteInteractionTickResult.Failed;
        }

        internal bool TryHandleAnimatedFallback(
            Vector3 finalDestination,
            out Vector3 issuedDestination,
            out bool handled)
        {
            issuedDestination = Vector3.zero;
            handled = false;
            if (_soldier == null || _agent == null)
                return false;

            EnsureRoundSessions();
            if (!_animatedFallbackActive
                && !AnimatedElevatorRideCoordinator.HasAvailableElevator(
                    message => ContractsBootstrap.Log?.LogInfo(
                        $"[MoonContracts.Blacksite] {message}")))
            {
                return false;
            }

            if (_animatedFallbackOwner != 0UL
                && _animatedFallbackOwner != _coordinator.OwnerToken
                && Time.time < _animatedFallbackExpiresAt)
            {
                _soldier.ApplyWorldInteractionNavigationPriority(isOperator: false);
                handled = true;
                issuedDestination = _coordinator.ClaimDestination(
                    _soldier.transform.position - _soldier.transform.forward * 1.2f);
                _soldier.IssueRawAgentDestination(issuedDestination);
                return true;
            }

            _animatedFallbackOwner = _coordinator.OwnerToken;
            _animatedFallbackExpiresAt = Time.time + SessionLifetimeSeconds;
            _soldier.ApplyWorldInteractionNavigationPriority(isOperator: true);
            bool restart;
            if (_animatedFallbackActive)
            {
                handled = _animatedFallback.TryContinueRide(
                    _soldier,
                    _agent,
                    finalDestination,
                    _soldier.IssueRawAgentDestination,
                    PauseForAnimatedElevator,
                    message => ContractsBootstrap.Log?.LogInfo(
                        $"[MoonContracts.Blacksite] {message}"),
                    out issuedDestination,
                    out restart);
            }
            else
            {
                handled = _animatedFallback.TryHandleDestination(
                    _soldier,
                    _agent,
                    finalDestination,
                    _soldier.IssueRawAgentDestination,
                    PauseForAnimatedElevator,
                    message => ContractsBootstrap.Log?.LogInfo(
                        $"[MoonContracts.Blacksite] {message}"),
                    out issuedDestination,
                    out restart);
                _animatedFallbackActive = handled;
            }

            if (restart || !handled)
            {
                _animatedFallbackActive = false;
                if (_animatedFallbackOwner == _coordinator.OwnerToken)
                {
                    _animatedFallbackOwner = 0UL;
                    _animatedFallbackExpiresAt = 0f;
                }
                _soldier.RestoreWorldInteractionNavigation();
            }
            else
            {
                _animatedFallbackExpiresAt = Time.time + SessionLifetimeSeconds;
            }
            return handled;
        }

        private void PauseForAnimatedElevator(float seconds)
        {
            _soldier.StopForWorldInteraction(seconds);
            if (seconds >= 0.3f)
                _soldier.PlayWorldInteractionGesture();
        }

        internal void Interrupt(BlacksiteInteractionTask task, string reason)
        {
            if (task?.Context is ElevatorContext context && context.Adapter?.Key != null)
            {
                int key = RuntimeHelpers.GetHashCode(context.Adapter.Key);
                if (Sessions.TryGetValue(key, out ElevatorSession session))
                {
                    session.Assigned.Remove(_coordinator.OwnerToken);
                    session.Boarded.Remove(_coordinator.OwnerToken);
                    if (session.OperatorToken == _coordinator.OwnerToken)
                    {
                        session.OperatorToken = 0UL;
                        session.NextOperatorCheckAt = 0f;
                    }
                    PromoteOperatorIfNeeded(session);
                    if (session.Assigned.Count == 0)
                        Sessions.Remove(key);
                }
                // #312 P0.3: port of AnimatedElevatorRideCoordinator.AbortRide. Restoring the agent
                // where the soldier happens to be standing is only safe on the ground; interrupted
                // mid-shaft it leaves him inside the shaft with the car gone. Resolve a NavMesh point
                // at the floor the cabin is currently at and warp him there instead.
                Vector3 restorePosition = _soldier.transform.position;
                bool warp = false;
                if (context.Stage == ElevatorStage.Ride
                    || (context.Stage == ElevatorStage.Board && context.AgentStateSaved))
                {
                    Vector3 floorPoint = ResolveCurrentFloorRecovery(context);
                    if (floorPoint != Vector3.zero)
                    {
                        restorePosition = floorPoint;
                        warp = true;
                    }
                }
                RestoreAgentAfterRide(context, restorePosition, warp);
            }
            ResetBoardApproachTracking();
            ContractsBootstrap.Log?.LogInfo(
                $"[MoonContracts.Blacksite] Elevator task interrupted: {reason}.");
        }

        internal void InterruptAnimatedFallback(string reason)
        {
            if (!_animatedFallbackActive)
                return;

            _animatedFallbackActive = false;
            _animatedFallback.Reset();
            if (_animatedFallbackOwner == _coordinator.OwnerToken)
            {
                _animatedFallbackOwner = 0UL;
                _animatedFallbackExpiresAt = 0f;
            }
            ContractsBootstrap.Log?.LogInfo(
                $"[MoonContracts.Blacksite] Animated elevator fallback interrupted: {reason}.");
        }

        public void Dispose()
        {
            InterruptAnimatedFallback("adapter disposed");
        }

        private BlacksiteInteractionTickResult TickCall(
            BlacksiteInteractionTask task,
            ElevatorContext context,
            ElevatorSession session,
            bool isOperator,
            out Vector3 issuedDestination)
        {
            issuedDestination = task != null
                ? task.ApproachPosition
                : _soldier.transform.position;
            object requestedFloor = context.SourceFloor ?? context.TargetFloor;
            if (requestedFloor == null)
                return FailTask(task);
            if (context.Adapter.DoorsAreOpen
                && context.Adapter.SameFloor(context.Adapter.CurrentFloor, requestedFloor))
            {
                if (context.CompleteAfterCall)
                {
                    task.TransitionTo(BlacksiteInteractionPhase.Complete);
                    RemoveParticipant(session);
                    return Complete(out issuedDestination);
                }

                PrepareBoarding(task, context, session);
                issuedDestination = task.ApproachPosition;
                return BlacksiteInteractionTickResult.Running;
            }

            if (!isOperator)
            {
                task.TransitionTo(BlacksiteInteractionPhase.Queued);
                issuedDestination = BuildElevatorQueuePosition(task.ApproachPosition);
                _soldier.IssueRawAgentDestination(issuedDestination);
                _coordinator.NotifyInteractionHold(issuedDestination, InteractionHoldSeconds);
                return BlacksiteInteractionTickResult.Running;
            }

            Vector3 callPosition = ResolveApproachPosition(
                context.Adapter.GetCallPosition(requestedFloor),
                _soldier.transform.position);
            task.ApproachPosition = callPosition;
            task.AlignPosition = context.Adapter.GetCallPosition(requestedFloor);
            issuedDestination = callPosition;
            _soldier.OverrideWorldInteractionStoppingDistance(ElevatorStoppingDistance);
            RefreshApproach(callPosition);
            // #312 P2.7: port of SmartElevatorRideCoordinator's early call. The button press is a
            // request, not an interaction that has to be animated at the panel, so the operator issues
            // it as soon as he is in range of the floor and the car travels while the squad walks.
            // The arrival gesture below is kept for flavour; the session latch keeps the call singular.
            float callDistance = HorizontalDistance(
                _soldier.transform.position,
                task.AlignPosition);
            if (!session.CommandIssued && callDistance <= EarlyCallDistance)
            {
                if (!IssueFloorCommand(task, context, session, requestedFloor, early: true))
                    return FailTask(task);
            }
            if (callDistance > CallUseRange)
                return CheckTaskDeadline(task);

            _soldier.StopForWorldInteraction(AlignSeconds);
            _soldier.FaceWorldInteraction(task.AlignPosition);
            if (!task.GesturePlayed)
            {
                task.GesturePlayed = true;
                _soldier.PlayWorldInteractionGesture();
                task.TransitionTo(BlacksiteInteractionPhase.Align);
                return BlacksiteInteractionTickResult.Running;
            }
            if (Time.time - task.PhaseStartedAt < AlignSeconds)
                return BlacksiteInteractionTickResult.Running;

            if (!session.CommandIssued
                && !IssueFloorCommand(task, context, session, requestedFloor, early: false))
            {
                return FailTask(task);
            }

            _soldier.StopForWorldInteraction(0.2f);
            _coordinator.NotifyInteractionHold(task.AlignPosition, InteractionHoldSeconds);
            if (Time.time >= session.MovementDeadline)
                return FailTask(task);
            return BlacksiteInteractionTickResult.Running;
        }

        private bool IssueFloorCommand(
            BlacksiteInteractionTask task,
            ElevatorContext context,
            ElevatorSession session,
            object requestedFloor,
            bool early)
        {
            if (!context.Adapter.GoToFloor(requestedFloor))
                return false;

            session.CommandIssued = true;
            session.RequestedFloor = requestedFloor;
            session.MovementDeadline = Time.time + CallWaitMaximumSeconds;
            task.OperationIssued = true;
            ContractsBootstrap.Log?.LogInfo(
                $"[MoonContracts.Blacksite] Elevator operator {_soldier.MemberIndex} " +
                $"{(early ? "early called" : "called")} " +
                $"{context.Adapter.GetFloorLabel(requestedFloor)} once for squad {_coordinator.SquadId}.");
            return true;
        }

        private BlacksiteInteractionTickResult TickBoard(
            BlacksiteInteractionTask task,
            ElevatorContext context,
            ElevatorSession session,
            bool isOperator,
            out Vector3 issuedDestination)
        {
            Transform inside = context.Adapter.InsideButton;
            if (inside == null)
                return FailTask(task, out issuedDestination);

            if (!context.Adapter.DoorsAreOpen)
            {
                issuedDestination = BuildElevatorQueuePosition(task.ApproachPosition);
                _soldier.IssueRawAgentDestination(issuedDestination);
                _coordinator.NotifyInteractionHold(issuedDestination, InteractionHoldSeconds);
                return CheckTaskDeadline(task);
            }

            Vector3 boardPosition = ResolveBoardPosition(
                context.Adapter,
                _soldier.MemberIndex);
            task.ApproachPosition = boardPosition;
            task.AlignPosition = inside.position;
            issuedDestination = boardPosition;
            _soldier.OverrideWorldInteractionStoppingDistance(ElevatorStoppingDistance);
            if (!context.Adapter.IsInside(_soldier.transform.position))
            {
                RefreshApproach(boardPosition);
                _coordinator.NotifyInteractionHold(boardPosition, 0f);
                float boardDistance = HorizontalDistance(
                    _soldier.transform.position,
                    boardPosition);
                if (boardDistance > BoardUseRange)
                {
                    bool stalled = IsBoardApproachStalled(boardPosition);
                    bool nearOpenCar = !stalled
                        && boardDistance <= BoardForceDistance
                        && HasClearPathTo(boardPosition);
                    if (!session.Assigned.Contains(_coordinator.OwnerToken)
                        || (!stalled && !nearOpenCar))
                    {
                        return CheckTaskDeadline(task);
                    }

                    ContractsBootstrap.Log?.LogInfo(
                        $"[MoonContracts.Blacksite] Soldier {_soldier.MemberIndex} force-boarded " +
                        $"elevator ({(stalled ? "stalled" : "near-open-car")}); " +
                        $"slot={boardPosition}, distance={boardDistance:0.00}.");
                    ForceBoard(boardPosition);
                    ResetBoardApproachTracking();
                }
            }

            if (context.Adapter.IsInside(_soldier.transform.position)
                || HorizontalDistance(_soldier.transform.position, inside.position) <= BoardUseRange)
            {
                session.Boarded.Add(_coordinator.OwnerToken);
                SaveAgentForRide(context);
                _soldier.StopForWorldInteraction(0.2f);
                context.LastInsidePosition = inside.position;
                context.RideOffset = _soldier.transform.position - inside.position;
                task.TransitionTo(BlacksiteInteractionPhase.Perform);
            }

            bool assignmentClosed = Time.time >= session.AssignmentClosesAt;
            bool allAboard = assignmentClosed && AllAssignedLivingMembersAboard(session);
            bool boardingTimedOut = Time.time >= session.BoardingDeadline;
            if (isOperator
                && session.Boarded.Contains(_coordinator.OwnerToken)
                && !session.CommandIssued
                && (allAboard || boardingTimedOut))
            {
                if (!context.Adapter.GoToFloor(context.TargetFloor))
                    return FailTask(task);
                session.CommandIssued = true;
                session.RequestedFloor = context.TargetFloor;
                session.MovementDeadline = Time.time + RideMaximumSeconds;
                ContractsBootstrap.Log?.LogInfo(
                    $"[MoonContracts.Blacksite] Elevator operator {_soldier.MemberIndex} activated " +
                    $"{context.Adapter.GetFloorLabel(context.TargetFloor)} once; " +
                    $"assigned={session.Assigned.Count}, aboard={session.Boarded.Count}, timeout={boardingTimedOut}.");
            }

            if (session.CommandIssued)
            {
                context.Stage = ElevatorStage.Ride;
                task.TransitionTo(BlacksiteInteractionPhase.Perform);
                ResetBoardApproachTracking();
            }
            else if (session.Boarded.Contains(_coordinator.OwnerToken))
            {
                // Aboard and waiting on the rest of the squad: a deliberate park, not a stall.
                _coordinator.NotifyInteractionHold(
                    _soldier.transform.position,
                    InteractionHoldSeconds);
            }
            return CheckTaskDeadline(task);
        }

        private BlacksiteInteractionTickResult TickRide(
            BlacksiteInteractionTask task,
            ElevatorContext context,
            ElevatorSession session,
            out Vector3 issuedDestination)
        {
            issuedDestination = _soldier.transform.position;
            Transform inside = context.Adapter.InsideButton;
            if (inside == null)
                return FailTask(task);

            CarryActorWithElevator(context, inside.position);
            _soldier.StopForWorldInteraction(0.2f);
            if (context.Adapter.DoorsAreOpen
                && context.Adapter.SameFloor(
                    context.Adapter.CurrentFloor,
                    context.TargetFloor))
            {
                context.Stage = ElevatorStage.Exit;
                context.ExitAllowedAt = Time.time
                    + Mathf.Clamp(_soldier.MemberIndex, 0, 9) * 0.18f;
                task.TransitionTo(BlacksiteInteractionPhase.Confirm);
                return BlacksiteInteractionTickResult.Running;
            }

            if (Time.time >= session.MovementDeadline)
                return FailTask(task);
            return BlacksiteInteractionTickResult.Running;
        }

        private BlacksiteInteractionTickResult TickExit(
            BlacksiteInteractionTask task,
            ElevatorContext context,
            ElevatorSession session,
            out Vector3 issuedDestination)
        {
            issuedDestination = _soldier.transform.position;
            if (Time.time < context.ExitAllowedAt)
            {
                _soldier.StopForWorldInteraction(0.15f);
                return BlacksiteInteractionTickResult.Running;
            }

            Vector3 exit = ResolveExitPosition(context);
            RestoreAgentAfterRide(context, exit, warp: true);
            issuedDestination = exit;
            _soldier.IssueRawAgentDestination(exit);
            RemoveParticipant(session);
            task.TransitionTo(BlacksiteInteractionPhase.Complete);
            return BlacksiteInteractionTickResult.Complete;
        }

        private ElevatorSession GetOrCreateSession(ElevatorContext context)
        {
            int key = RuntimeHelpers.GetHashCode(context.Adapter.Key);
            if (Sessions.TryGetValue(key, out ElevatorSession existing))
            {
                if (existing.ExpiresAt <= Time.time
                    || existing.Adapter?.Key == null
                    || existing.SquadId != _coordinator.SquadId)
                {
                    Sessions.Remove(key);
                }
                else
                {
                    if (existing.Assigned.Count >= MaximumAssignedMembers
                        && !existing.Assigned.Contains(_coordinator.OwnerToken))
                    {
                        return null;
                    }
                    if (!existing.Assigned.Contains(_coordinator.OwnerToken)
                        && existing.BoardingStarted
                        && (existing.CommandIssued
                            || Time.time >= existing.AssignmentClosesAt))
                    {
                        return null;
                    }
                    return existing;
                }
            }

            object requestedFloor = context.Stage == ElevatorStage.Call
                ? context.SourceFloor ?? context.TargetFloor
                : context.TargetFloor;
            var session = new ElevatorSession
            {
                Adapter = context.Adapter,
                SquadId = _coordinator.SquadId,
                OperatorToken = _coordinator.OwnerToken,
                RequestedFloor = requestedFloor,
                RideMode = context.Stage != ElevatorStage.Call || !context.CompleteAfterCall,
                BoardingStarted = context.Stage == ElevatorStage.Board,
                CommandIssued = false,
                AssignmentClosesAt = Time.time + AssignmentWindowSeconds,
                BoardingDeadline = Time.time + BoardingTimeoutSeconds,
                MovementDeadline = Time.time + CallWaitMaximumSeconds,
                ExpiresAt = Time.time + SessionLifetimeSeconds
            };
            session.Assigned.Add(_coordinator.OwnerToken);
            Sessions[key] = session;
            return session;
        }

        private void PrepareBoarding(
            BlacksiteInteractionTask task,
            ElevatorContext context,
            ElevatorSession session)
        {
            context.Stage = ElevatorStage.Board;
            context.SourceFloor = session.RequestedFloor;
            session.RideMode = true;
            if (!session.BoardingStarted)
            {
                session.BoardingStarted = true;
                session.RequestedFloor = context.TargetFloor;
                session.CommandIssued = false;
                session.AssignmentClosesAt = Time.time + AssignmentWindowSeconds;
                session.BoardingDeadline = Time.time + BoardingTimeoutSeconds;
                session.MovementDeadline = Time.time + RideMaximumSeconds;
                session.Boarded.Clear();
            }
            // The task deadline was budgeted for the walk to the call button; boarding plus a full
            // shaft traversal is a separate, much longer budget (P2.9) and must not inherit it.
            task.Deadline = Time.time + RideMaximumSeconds;
            task.GesturePlayed = false;
            ResetBoardApproachTracking();
            task.ApproachPosition = ResolveBoardPosition(
                context.Adapter,
                _soldier.MemberIndex);
            task.AlignPosition = context.Adapter.InsideButton.position;
            task.TransitionTo(BlacksiteInteractionPhase.Approach);
        }

        private bool AllAssignedLivingMembersAboard(ElevatorSession session)
        {
            if (session == null)
                return false;

            ActiveSoldierScratch.Clear();
            MoonEscalationState.CollectActiveBlacksiteSoldiers(ActiveSoldierScratch);
            for (int i = 0; i < ActiveSoldierScratch.Count; i++)
            {
                BlacksiteSoldierAI soldier = ActiveSoldierScratch[i];
                if (soldier == null
                    || soldier.isEnemyDead
                    || soldier.SquadId != session.SquadId)
                {
                    continue;
                }

                ulong token = soldier.NetworkObject != null
                    && soldier.NetworkObject.IsSpawned
                        ? soldier.NetworkObject.NetworkObjectId
                        : (ulong)(uint)soldier.GetInstanceID();
                if (session.Assigned.Contains(token)
                    && !session.Boarded.Contains(token))
                {
                    return false;
                }
            }
            return true;
        }

        private static void PromoteOperatorIfNeeded(ElevatorSession session)
        {
            if (session == null)
                return;

            // Both the validity check and the election walk every soldier in the scene;
            // twice a second is enough to notice a dead or departed operator.
            if (Time.time < session.NextOperatorCheckAt)
                return;
            session.NextOperatorCheckAt = Time.time + OperatorPromotionInterval;

            if (session.OperatorToken != 0UL
                && IsLivingSoldierToken(session.OperatorToken, session.SquadId))
            {
                return;
            }

            session.OperatorToken = 0UL;
            foreach (ulong token in session.Assigned)
            {
                if (!IsLivingSoldierToken(token, session.SquadId))
                    continue;
                if (session.OperatorToken == 0UL || token < session.OperatorToken)
                    session.OperatorToken = token;
            }
        }

        private static bool IsLivingSoldierToken(ulong token, ulong squadId)
        {
            ActiveSoldierScratch.Clear();
            MoonEscalationState.CollectActiveBlacksiteSoldiers(ActiveSoldierScratch);
            for (int i = 0; i < ActiveSoldierScratch.Count; i++)
            {
                BlacksiteSoldierAI soldier = ActiveSoldierScratch[i];
                if (soldier == null || soldier.isEnemyDead || soldier.SquadId != squadId)
                    continue;
                ulong candidate = soldier.NetworkObject != null
                    && soldier.NetworkObject.IsSpawned
                        ? soldier.NetworkObject.NetworkObjectId
                        : (ulong)(uint)soldier.GetInstanceID();
                if (candidate == token)
                    return true;
            }
            return false;
        }

        private void RemoveParticipant(ElevatorSession session)
        {
            if (session == null)
                return;
            session.Assigned.Remove(_coordinator.OwnerToken);
            session.Boarded.Remove(_coordinator.OwnerToken);
            if (session.OperatorToken == _coordinator.OwnerToken)
            {
                session.OperatorToken = 0UL;
                session.NextOperatorCheckAt = 0f;
            }
            PromoteOperatorIfNeeded(session);
            if (session.Assigned.Count == 0 && session.Adapter?.Key != null)
                Sessions.Remove(RuntimeHelpers.GetHashCode(session.Adapter.Key));
        }

        private void RefreshApproach(Vector3 destination)
        {
            if (Time.time < _nextApproachRefreshAt)
                return;
            _nextApproachRefreshAt = Time.time + 0.22f;
            _soldier.IssueRawAgentDestination(destination);
        }

        private Vector3 BuildElevatorQueuePosition(Vector3 anchor)
        {
            Vector3 away = _soldier.transform.position - anchor;
            away.y = 0f;
            if (away.sqrMagnitude < 0.01f)
                away = -_soldier.transform.forward;
            away.Normalize();
            Vector3 side = Vector3.Cross(Vector3.up, away);
            float sign = ((_soldier.MemberIndex + _soldier.FormationSlot) & 1) == 0
                ? 1f
                : -1f;
            Vector3 candidate = anchor
                + away * (2.2f + (_soldier.MemberIndex % 3) * 0.8f)
                + side * sign * (1f + (_soldier.MemberIndex / 3) * 0.65f);
            if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 4f, NavMesh.AllAreas))
                return hit.position;
            return candidate;
        }

        private static Vector3 ResolveApproachPosition(
            Vector3 anchor,
            Vector3 actorPosition)
        {
            Vector3 away = actorPosition - anchor;
            away.y = 0f;
            if (away.sqrMagnitude < 0.01f)
                away = Vector3.forward;
            away.Normalize();
            float[] offsets = { 0.8f, 1.2f, 1.8f, 2.5f };
            for (int i = 0; i < offsets.Length; i++)
            {
                Vector3 candidate = anchor + away * offsets[i];
                if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 3f, NavMesh.AllAreas))
                    return hit.position;
            }
            return anchor;
        }

        private static Vector3 ResolveBoardPosition(
            IElevatorAdapter adapter,
            int memberIndex)
        {
            Transform inside = adapter?.InsideButton;
            if (inside == null)
                return Vector3.zero;
            float angle = (memberIndex * 137.5f) * Mathf.Deg2Rad;
            float radius = 0.36f + Mathf.Clamp(memberIndex / 6, 0, 2) * 0.28f;
            var direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            // #312 P2.10: one sample was not enough -- a cabin whose interior mesh is narrower than the
            // spiral radius fell straight through to the raw inside button, which is where every member
            // then stacked. Walk the slot inward and outward before giving up on the fan.
            float[] radii = { radius, radius * 0.65f, radius * 1.45f, 0f };
            for (int i = 0; i < radii.Length; i++)
            {
                Vector3 candidate = inside.position + direction * radii[i];
                if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 2.5f, NavMesh.AllAreas))
                    return hit.position;
            }
            return inside.position;
        }

        private Vector3 ResolveExitPosition(ElevatorContext context)
        {
            Vector3 anchor = context.Adapter.GetCallPosition(context.TargetFloor);
            Vector3 away = context.FinalDestination - anchor;
            away.y = 0f;
            if (away.sqrMagnitude < 0.01f)
                away = _soldier.transform.forward;
            away.Normalize();
            Vector3 side = Vector3.Cross(Vector3.up, away);
            float sign = (_soldier.MemberIndex & 1) == 0 ? 1f : -1f;
            Vector3 candidate = anchor
                + away * (1.4f + (_soldier.MemberIndex % 3) * 0.45f)
                + side * sign * 0.55f;
            if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 5f, NavMesh.AllAreas))
                return hit.position;
            return candidate;
        }

        private Vector3 ResolveCurrentFloorRecovery(ElevatorContext context)
        {
            if (context?.Adapter == null)
                return Vector3.zero;

            Vector3 anchor = Vector3.zero;
            object currentFloor = context.Adapter.CurrentFloor;
            if (currentFloor != null)
                anchor = context.Adapter.GetCallPosition(currentFloor);

            if (anchor == Vector3.zero)
            {
                // No live current-floor read (a disabled adapter, a floor the link never named):
                // fall back to whichever known floor anchor sits closest to the cabin's height.
                Transform inside = context.Adapter.InsideButton;
                float cabinHeight = inside != null
                    ? inside.position.y
                    : _soldier.transform.position.y;
                Vector3 source = context.SourceFloor != null
                    ? context.Adapter.GetCallPosition(context.SourceFloor)
                    : Vector3.zero;
                Vector3 target = context.TargetFloor != null
                    ? context.Adapter.GetCallPosition(context.TargetFloor)
                    : Vector3.zero;
                if (source == Vector3.zero)
                    anchor = target;
                else if (target == Vector3.zero)
                    anchor = source;
                else
                    anchor = Mathf.Abs(source.y - cabinHeight) <= Mathf.Abs(target.y - cabinHeight)
                        ? source
                        : target;
            }

            if (anchor == Vector3.zero)
                return Vector3.zero;
            return ResolveApproachPosition(anchor, _soldier.transform.position);
        }

        // #312 P2.8: port of SmartElevatorRideCoordinator.IsElevatorApproachStalled. Boarding is the
        // one leg where the agent routinely cannot finish: the cabin lip, the door frame and the rest
        // of the squad all block the last metre, and a soldier who never boards holds the whole squad.
        private bool IsBoardApproachStalled(Vector3 boardPosition)
        {
            float distance = HorizontalDistance(_soldier.transform.position, boardPosition);
            if (distance > BoardStallForceDistance)
            {
                ResetBoardApproachTracking();
                return false;
            }

            if (float.IsInfinity(_lastBoardApproachDistance)
                || Vector3.Distance(_lastBoardApproachDestination, boardPosition) > 1.5f)
            {
                _lastBoardApproachDestination = boardPosition;
                _lastBoardApproachDistance = distance;
                _lastBoardApproachProgressAt = Time.time;
                return false;
            }

            if (distance + BoardStallProgressEpsilon < _lastBoardApproachDistance)
            {
                _lastBoardApproachDistance = distance;
                _lastBoardApproachProgressAt = Time.time;
                return false;
            }

            return Time.time - _lastBoardApproachProgressAt >= BoardStallSeconds;
        }

        private void ResetBoardApproachTracking()
        {
            _lastBoardApproachDestination = Vector3.zero;
            _lastBoardApproachDistance = float.PositiveInfinity;
            _lastBoardApproachProgressAt = 0f;
        }

        private bool HasClearPathTo(Vector3 destination)
        {
            if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh)
                return false;
            if (Time.time < _nextClearPathCheckAt)
                return _lastClearPathResult;

            _nextClearPathCheckAt = Time.time + ClearPathCheckInterval;
            try
            {
                if (_clearPathScratch == null)
                    _clearPathScratch = new NavMeshPath();
                _lastClearPathResult = _agent.CalculatePath(destination, _clearPathScratch)
                    && _clearPathScratch.status == NavMeshPathStatus.PathComplete;
            }
            catch
            {
                _lastClearPathResult = false;
            }

            return _lastClearPathResult;
        }

        // The warp target is this soldier's own fanned slot, never the inside button: warping every
        // assigned member onto the button stacks the squad in one spot inside the cabin.
        private void ForceBoard(Vector3 boardPosition)
        {
            if (_agent != null && _agent.enabled)
            {
                try
                {
                    if (_agent.isOnNavMesh)
                        _agent.ResetPath();
                    _agent.Warp(boardPosition);
                }
                catch (Exception e)
                {
                    ContractsBootstrap.Log?.LogDebug(
                        $"[MoonContracts.Blacksite] Elevator force-board warp skipped: {e.Message}");
                }
            }

            _soldier.transform.position = boardPosition;
            _soldier.serverPosition = boardPosition;
            _soldier.NotifyTeleported();
        }

        private void SaveAgentForRide(ElevatorContext context)
        {
            if (context.AgentStateSaved || _agent == null || !_agent.enabled)
                return;
            context.AgentStateSaved = true;
            context.AgentUpdatePosition = _agent.updatePosition;
            if (_agent.isOnNavMesh && _agent.hasPath)
                _agent.ResetPath();
            _agent.isStopped = true;
            _soldier.SyncMotionHeldFromAgent(true);
            _agent.updatePosition = false;
        }

        private void CarryActorWithElevator(
            ElevatorContext context,
            Vector3 insidePosition)
        {
            SaveAgentForRide(context);
            Vector3 delta = insidePosition - context.LastInsidePosition;
            if (delta.sqrMagnitude > 0f && delta.sqrMagnitude < 100f)
                _soldier.transform.position += delta;
            context.LastInsidePosition = insidePosition;
            _soldier.serverPosition = _soldier.transform.position;
            _soldier.MoveWithMineshaftElevator();
        }

        private void RestoreAgentAfterRide(
            ElevatorContext context,
            Vector3 position,
            bool warp)
        {
            if (context == null || _agent == null || !_agent.enabled)
                return;

            _agent.updatePosition = context.AgentStateSaved
                ? context.AgentUpdatePosition
                : true;
            if (warp)
            {
                try
                {
                    _agent.Warp(position);
                    _soldier.transform.position = position;
                    _soldier.serverPosition = position;
                    _soldier.NotifyTeleported();
                }
                catch (Exception e)
                {
                    ContractsBootstrap.Log?.LogDebug(
                        $"[MoonContracts.Blacksite] Elevator endpoint agent reset skipped: {e.Message}");
                }
            }
            _agent.isStopped = false;
            _soldier.SyncMotionHeldFromAgent(false);
            context.AgentStateSaved = false;
        }

        private static bool TryCreateSmartAdapter(
            object elevatorFloor,
            out SmartElevatorAdapter adapter)
        {
            adapter = null;
            if (!TryGetSmartFloorAccessor(
                    elevatorFloor,
                    out SmartFloorAccessor floorAccessor,
                    logFailure: true))
            {
                return false;
            }

            object elevator = floorAccessor.Elevator.GetValue(elevatorFloor);
            if (elevator == null)
                return LogAdapterFailure("ElevatorFloor.Elevator value");
            Type elevatorType = elevator.GetType();
            if (DisabledSmartElevatorTypes.Contains(elevatorType))
                return false;
            if (!SmartElevatorAccessors.TryGetValue(
                    elevatorType,
                    out SmartElevatorAccessor elevatorAccessor))
            {
                Type interfaceType = FindElevatorInterface(elevatorType);
                if (interfaceType == null)
                {
                    DisabledSmartElevatorTypes.Add(elevatorType);
                    return LogAdapterFailure(ElevatorInterfaceTypeName);
                }
                const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance;
                elevatorAccessor = new SmartElevatorAccessor
                {
                    InsideButton = interfaceType.GetProperty(
                        "InsideButtonNavMeshNode",
                        flags),
                    DoorsAreOpen = interfaceType.GetProperty("DoorsAreOpen", flags),
                    CurrentFloor = interfaceType.GetProperty("CurrentFloor", flags),
                    IsInside = interfaceType.GetMethod(
                        "IsInsideElevator",
                        flags,
                        null,
                        new[] { typeof(Vector3) },
                        null)
                };
                if (elevatorAccessor.InsideButton == null
                    || elevatorAccessor.DoorsAreOpen == null
                    || elevatorAccessor.CurrentFloor == null
                    || elevatorAccessor.IsInside == null)
                {
                    DisabledSmartElevatorTypes.Add(elevatorType);
                    return LogAdapterFailure(
                        $"{ElevatorInterfaceTypeName} required members on {elevatorType.FullName}");
                }
                SmartElevatorAccessors[elevatorType] = elevatorAccessor;
            }

            adapter = new SmartElevatorAdapter(elevator, elevatorAccessor);
            return adapter.InsideButton != null;
        }

        private static bool TryGetSmartFloorAccessor(
            object elevatorFloor,
            out SmartFloorAccessor accessor,
            bool logFailure)
        {
            accessor = null;
            if (elevatorFloor == null)
            {
                if (logFailure)
                    LogAdapterFailure("ElevatorFloor value");
                return false;
            }

            Type floorType = elevatorFloor.GetType();
            if (DisabledSmartFloorTypes.Contains(floorType))
                return false;
            if (SmartFloorAccessors.TryGetValue(floorType, out accessor))
                return true;
            const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance;
            accessor = new SmartFloorAccessor
            {
                Elevator = floorType.GetProperty("Elevator", flags),
                CallButton = floorType.GetProperty("CallButtonNavMeshNode", flags),
                CallElevator = floorType.GetMethod(
                    "CallElevator",
                    flags,
                    null,
                    Type.EmptyTypes,
                    null)
            };
            if (accessor.Elevator == null
                || accessor.CallButton == null
                || accessor.CallElevator == null)
            {
                accessor = null;
                DisabledSmartFloorTypes.Add(floorType);
                if (logFailure)
                {
                    LogAdapterFailure(
                        $"ElevatorFloor required members on {floorType.FullName}");
                }
                return false;
            }
            SmartFloorAccessors[floorType] = accessor;
            return true;
        }

        private static Type FindElevatorInterface(Type elevatorType)
        {
            if (elevatorType == null)
                return null;
            Type[] interfaces = elevatorType.GetInterfaces();
            for (int i = 0; i < interfaces.Length; i++)
            {
                if (string.Equals(
                        interfaces[i].FullName,
                        ElevatorInterfaceTypeName,
                        StringComparison.Ordinal))
                {
                    return interfaces[i];
                }
            }
            return null;
        }

        private static bool LogAdapterFailure(string missing)
        {
            if (LoggedAdapterFailures.Add(missing ?? "<unknown>"))
            {
                ContractsBootstrap.Log?.LogWarning(
                    $"[MoonContracts.Blacksite] Elevator adapter disabled for one integration: missing {missing}.");
            }
            return false;
        }

        private static NativeMineshaftAdapter GetNativeAdapter(
            MineshaftElevatorController controller)
        {
            int key = controller.GetInstanceID();
            if (!NativeAdapters.TryGetValue(key, out NativeMineshaftAdapter adapter))
            {
                adapter = new NativeMineshaftAdapter(controller);
                NativeAdapters[key] = adapter;
            }
            return adapter;
        }

        private static void EnsureRoundSessions()
        {
            RoundManager round = RoundManager.Instance;
            int roundKey = GetRoundKey();
            if (ReferenceEquals(round, _sessionRound)
                && roundKey == _sessionRoundKey)
                return;
            Sessions.Clear();
            NativeAdapters.Clear();
            _sessionRound = round;
            _sessionRoundKey = roundKey;
            _nextSessionCleanupAt = 0f;
            _animatedFallbackOwner = 0UL;
            _animatedFallbackExpiresAt = 0f;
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

        private static void CleanupSessions()
        {
            if (Time.time < _nextSessionCleanupAt)
                return;
            _nextSessionCleanupAt = Time.time + 1f;
            ExpiredSessionKeys.Clear();
            foreach (KeyValuePair<int, ElevatorSession> entry in Sessions)
            {
                if (entry.Value.Adapter?.Key == null
                    || entry.Value.ExpiresAt <= Time.time)
                {
                    ExpiredSessionKeys.Add(entry.Key);
                }
            }
            for (int i = 0; i < ExpiredSessionKeys.Count; i++)
                Sessions.Remove(ExpiredSessionKeys[i]);
        }

        private BlacksiteInteractionTickResult CheckTaskDeadline(
            BlacksiteInteractionTask task)
        {
            if (Time.time < task.Deadline)
                return BlacksiteInteractionTickResult.Running;
            task.TransitionTo(BlacksiteInteractionPhase.Failed);
            return BlacksiteInteractionTickResult.Failed;
        }

        private static BlacksiteInteractionTickResult FailTask(
            BlacksiteInteractionTask task)
        {
            task?.TransitionTo(BlacksiteInteractionPhase.Failed);
            return BlacksiteInteractionTickResult.Failed;
        }

        private static BlacksiteInteractionTickResult FailTask(
            BlacksiteInteractionTask task,
            out Vector3 issuedDestination)
        {
            issuedDestination = Vector3.zero;
            return FailTask(task);
        }

        private static BlacksiteInteractionTickResult Complete(
            out Vector3 issuedDestination)
        {
            issuedDestination = Vector3.zero;
            return BlacksiteInteractionTickResult.Complete;
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }
    }
}
