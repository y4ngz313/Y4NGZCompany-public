using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.AI;

using Y4NGZCompany.Bootstrap;
namespace Y4NGZCompany.Escalations.BlacksiteRetrieval
{
    internal sealed class BlacksiteDoorInteraction
    {
        private const float PathProbeRadius = 0.34f;
        private const float PathProbeHeight = 1.05f;
        private const float PartialPathProbeExtension = 6f;
        private const float DoorUseRange = 1.75f;
        private const float ApproachRefreshSeconds = 0.22f;
        private const float AlignSeconds = 0.38f;
        private const float ConfirmTimeoutSeconds = 3f;
        private const float DoorStoppingDistance = 0.28f;
        private const float LockedDoorLogCooldown = 8f;
        private static readonly RaycastHit[] PathHits = new RaycastHit[24];
        private static readonly Dictionary<int, float> LockedDoorLogTimes =
            new Dictionary<int, float>();

        private static bool _compatibilityResolved;
        private static bool _loggedMissingDoorState;
        private static FieldInfo _doorOpenedField;
        private static PropertyInfo _doorOpenedProperty;

        private readonly BlacksiteInteractionCoordinator _coordinator;
        private readonly BlacksiteSoldierAI _soldier;
        private readonly NavMeshAgent _agent;
        private readonly NavMeshPath _probePath = new NavMeshPath();
        private readonly NavMeshPath _confirmPath = new NavMeshPath();
        private float _nextApproachRefreshAt;

        private sealed class DoorContext
        {
            internal DoorLock Door;
            internal AnimatedObjectTrigger AnimatedTrigger;
        }

        internal BlacksiteDoorInteraction(
            BlacksiteInteractionCoordinator coordinator,
            BlacksiteSoldierAI soldier,
            NavMeshAgent agent)
        {
            _coordinator = coordinator;
            _soldier = soldier;
            _agent = agent;
            EnsureCompatibilityResolved();
        }

        internal bool TryCreatePathTask(
            Vector3 finalDestination,
            out BlacksiteInteractionTask task,
            out bool blockedByLockedDoor,
            out Vector3 blockedRouteDestination)
        {
            task = null;
            blockedByLockedDoor = false;
            blockedRouteDestination = Vector3.zero;
            if (_soldier == null || _agent == null || !_agent.enabled || !_agent.isOnNavMesh)
                return false;

            _probePath.ClearCorners();
            bool pathCalculated;
            try
            {
                pathCalculated = _agent.CalculatePath(finalDestination, _probePath);
            }
            catch
            {
                return false;
            }

            if (!pathCalculated || _probePath.corners == null || _probePath.corners.Length == 0)
                return false;

            if (!TryFindInteractionOnPath(
                    _probePath,
                    finalDestination,
                    out DoorLock door,
                    out AnimatedObjectTrigger animated))
            {
                return false;
            }

            if (door != null && DoorIsOpen(door))
                return false;
            if (door == null && animated != null && animated.isBool && animated.boolValue)
                return false;

            if (door != null && door.isLocked)
            {
                blockedByLockedDoor = true;
                TryResolveLockedDoorDetour(door, finalDestination, out blockedRouteDestination);
                LogLockedDoorRepath(door, blockedRouteDestination);
                return false;
            }

            object target = (object)door ?? animated;
            if (target == null)
                return false;

            Vector3 anchor = ResolveInteractionAnchor(door, animated);
            Vector3 approach = ResolveApproachPoint(anchor, target);
            Vector3 confirm = ResolveConfirmPoint(anchor, finalDestination);
            string label = door != null
                ? $"door '{door.gameObject.name}'"
                : $"path gate '{animated.gameObject.name}'";
            task = new BlacksiteInteractionTask(
                BlacksiteInteractionKind.Door,
                target,
                approach,
                finalDestination,
                label)
            {
                AlignPosition = anchor,
                ConfirmPosition = confirm,
                Context = new DoorContext
                {
                    Door = door,
                    AnimatedTrigger = animated ?? ResolveAnimatedTrigger(door)
                },
                Deadline = Time.time + 12f
            };
            return true;
        }

        internal BlacksiteInteractionTickResult Tick(
            BlacksiteInteractionTask task,
            out Vector3 issuedDestination)
        {
            issuedDestination = task != null ? task.ApproachPosition : _soldier.transform.position;
            if (task == null || !(task.Context is DoorContext context))
                return BlacksiteInteractionTickResult.Failed;
            if (_soldier == null || _soldier.IsWorldInteractionInterrupted)
                return BlacksiteInteractionTickResult.Failed;
            if (context.Door != null && context.Door.isLocked)
            {
                task.TransitionTo(BlacksiteInteractionPhase.Repath);
                return BlacksiteInteractionTickResult.Repath;
            }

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
                    _soldier.OverrideWorldInteractionStoppingDistance(DoorStoppingDistance);
                    issuedDestination = task.ApproachPosition;
                    if (Time.time >= _nextApproachRefreshAt)
                    {
                        _nextApproachRefreshAt = Time.time + ApproachRefreshSeconds;
                        _soldier.IssueRawAgentDestination(task.ApproachPosition);
                    }

                    if (HorizontalDistance(_soldier.transform.position, task.ApproachPosition) > DoorUseRange)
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
                    _soldier.StopForWorldInteraction(0.35f);
                    if (!IssueOpen(context, task.Label))
                    {
                        task.TransitionTo(BlacksiteInteractionPhase.Failed);
                        return BlacksiteInteractionTickResult.Failed;
                    }

                    task.OperationIssued = true;
                    task.Deadline = Time.time + ConfirmTimeoutSeconds;
                    task.TransitionTo(BlacksiteInteractionPhase.Confirm);
                    return BlacksiteInteractionTickResult.Running;

                case BlacksiteInteractionPhase.Confirm:
                    _soldier.StopForWorldInteraction(0.12f);
                    bool logicalOpen = context.Door != null
                        ? DoorIsOpen(context.Door)
                        : context.AnimatedTrigger != null
                            && (!context.AnimatedTrigger.isBool || context.AnimatedTrigger.boolValue);
                    bool pathOpen = logicalOpen && HasTraversablePath(task.ConfirmPosition);
                    if (logicalOpen && pathOpen)
                    {
                        task.TransitionTo(BlacksiteInteractionPhase.Complete);
                        return BlacksiteInteractionTickResult.Complete;
                    }

                    if (Time.time < task.Deadline)
                        return BlacksiteInteractionTickResult.Running;

                    task.FailureCount++;
                    if (!logicalOpen && task.FailureCount < 2)
                    {
                        IssueOpen(context, task.Label + " confirm retry");
                        task.Deadline = Time.time + ConfirmTimeoutSeconds;
                        return BlacksiteInteractionTickResult.Running;
                    }

                    task.TransitionTo(BlacksiteInteractionPhase.Repath);
                    return BlacksiteInteractionTickResult.Repath;
            }

            return BlacksiteInteractionTickResult.Failed;
        }

        private bool TryFindInteractionOnPath(
            NavMeshPath path,
            Vector3 finalDestination,
            out DoorLock door,
            out AnimatedObjectTrigger animated)
        {
            door = null;
            animated = null;
            Vector3[] corners = path.corners;
            for (int i = 1; i < corners.Length; i++)
            {
                if (TryProbeSegment(corners[i - 1], corners[i], out door, out animated))
                    return true;
            }

            Vector3 last = corners[corners.Length - 1];
            Vector3 extension = finalDestination - last;
            extension.y = 0f;
            if (extension.sqrMagnitude < 0.04f)
                return false;
            if (extension.magnitude > PartialPathProbeExtension)
                extension = extension.normalized * PartialPathProbeExtension;
            return TryProbeSegment(last, last + extension, out door, out animated);
        }

        private static bool TryProbeSegment(
            Vector3 from,
            Vector3 to,
            out DoorLock door,
            out AnimatedObjectTrigger animated)
        {
            door = null;
            animated = null;
            Vector3 delta = to - from;
            float distance = delta.magnitude;
            if (distance < 0.05f)
                return false;

            Vector3 origin = from + Vector3.up * PathProbeHeight;
            int count = Physics.SphereCastNonAlloc(
                origin,
                PathProbeRadius,
                delta / distance,
                PathHits,
                distance,
                ~0,
                QueryTriggerInteraction.Collide);
            float bestDistance = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                Collider collider = PathHits[i].collider;
                if (collider == null)
                    continue;

                DoorLock candidateDoor = collider.GetComponentInParent<DoorLock>();
                if (candidateDoor != null && PathHits[i].distance < bestDistance)
                {
                    door = candidateDoor;
                    animated = ResolveAnimatedTrigger(candidateDoor);
                    bestDistance = PathHits[i].distance;
                    continue;
                }

                AnimatedObjectTrigger candidateAnimated =
                    collider.GetComponentInParent<AnimatedObjectTrigger>();
                if (candidateAnimated == null
                    || !IsUsablePathGate(candidateAnimated)
                    || PathHits[i].distance >= bestDistance)
                {
                    continue;
                }

                door = null;
                animated = candidateAnimated;
                bestDistance = PathHits[i].distance;
            }

            return door != null || animated != null;
        }

        private bool TryResolveLockedDoorDetour(
            DoorLock door,
            Vector3 finalDestination,
            out Vector3 detour)
        {
            detour = Vector3.zero;
            if (door == null || _agent == null || !_agent.enabled || !_agent.isOnNavMesh)
                return false;

            Vector3 through = door.transform.position - _soldier.transform.position;
            through.y = 0f;
            if (through.sqrMagnitude < 0.01f)
                through = door.transform.forward;
            through.Normalize();
            Vector3 side = Vector3.Cross(Vector3.up, through);
            Vector3[] candidates =
            {
                door.transform.position + side * 4f + through * 2.5f,
                door.transform.position - side * 4f + through * 2.5f,
                door.transform.position + side * 5.5f,
                door.transform.position - side * 5.5f
            };

            float bestLength = float.PositiveInfinity;
            for (int i = 0; i < candidates.Length; i++)
            {
                if (!NavMesh.SamplePosition(candidates[i], out NavMeshHit hit, 3f, NavMesh.AllAreas))
                    continue;

                var first = new NavMeshPath();
                var second = new NavMeshPath();
                if (!NavMesh.CalculatePath(
                        _soldier.transform.position,
                        hit.position,
                        NavMesh.AllAreas,
                        first)
                    || first.status != NavMeshPathStatus.PathComplete
                    || !NavMesh.CalculatePath(
                        hit.position,
                        finalDestination,
                        NavMesh.AllAreas,
                        second)
                    || second.status != NavMeshPathStatus.PathComplete)
                {
                    continue;
                }

                float length = EstimatePathLength(first) + EstimatePathLength(second);
                if (length >= bestLength)
                    continue;
                bestLength = length;
                detour = hit.position;
            }

            return detour != Vector3.zero;
        }

        private static bool IssueOpen(DoorContext context, string label)
        {
            if (context == null)
                return false;
            if (context.Door != null && context.Door.isLocked)
                return false;

            try
            {
                AnimatedObjectTrigger animated = context.AnimatedTrigger;
                if (animated != null)
                {
                    animated.TriggerAnimationNonPlayer(
                        playSecondaryAudios: false,
                        overrideBool: true,
                        setBoolFalse: false);
                }

                if (context.Door != null)
                {
                    context.Door.OpenDoorAsEnemyServerRpc();
                    if (!DoorIsOpen(context.Door))
                        context.Door.OpenDoorAsEnemy();
                }

                ContractsBootstrap.Log?.LogInfo(
                    $"[MoonContracts.Blacksite] Operated {label} through vanilla non-player animation and enemy-open RPC.");
                return context.Door != null || animated != null;
            }
            catch (Exception e)
            {
                ContractsBootstrap.Log?.LogWarning(
                    $"[MoonContracts.Blacksite] Could not operate {label}: {e.Message}");
                return false;
            }
        }

        private bool HasTraversablePath(Vector3 confirmPosition)
        {
            if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh)
                return false;

            Vector3 resolved = confirmPosition;
            if (NavMesh.SamplePosition(confirmPosition, out NavMeshHit hit, 3f, NavMesh.AllAreas))
                resolved = hit.position;
            _confirmPath.ClearCorners();
            return _agent.CalculatePath(resolved, _confirmPath)
                && _confirmPath.status == NavMeshPathStatus.PathComplete;
        }

        private Vector3 ResolveApproachPoint(Vector3 anchor, object target)
        {
            Vector3 away = _soldier.transform.position - anchor;
            away.y = 0f;
            if (away.sqrMagnitude < 0.01f)
            {
                Transform transform = ResolveTargetTransform(target);
                away = transform != null ? -transform.forward : -_soldier.transform.forward;
            }
            away.Normalize();

            Vector3[] candidates =
            {
                anchor + away * 0.8f,
                anchor + away * 1.15f,
                anchor + away * 1.5f,
                anchor
            };
            for (int i = 0; i < candidates.Length; i++)
            {
                if (NavMesh.SamplePosition(candidates[i], out NavMeshHit hit, 2f, NavMesh.AllAreas))
                    return hit.position;
            }
            return anchor;
        }

        private Vector3 ResolveConfirmPoint(Vector3 anchor, Vector3 finalDestination)
        {
            Vector3 through = anchor - _soldier.transform.position;
            through.y = 0f;
            if (through.sqrMagnitude < 0.01f)
                through = finalDestination - anchor;
            if (through.sqrMagnitude < 0.01f)
                through = _soldier.transform.forward;
            through.Normalize();
            Vector3 candidate = anchor + through * 2.4f;
            if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 3f, NavMesh.AllAreas))
                return hit.position;
            return candidate;
        }

        private static Vector3 ResolveInteractionAnchor(
            DoorLock door,
            AnimatedObjectTrigger animated)
        {
            if (door != null)
            {
                if (door.lockPickerPosition != null)
                    return door.lockPickerPosition.position;
                if (door.doorTrigger != null)
                    return door.doorTrigger.transform.position;
                return door.transform.position;
            }
            return animated != null ? animated.transform.position : Vector3.zero;
        }

        private static Transform ResolveTargetTransform(object target)
        {
            if (target is Component component)
                return component.transform;
            if (target is GameObject gameObject)
                return gameObject.transform;
            return target as Transform;
        }

        private static AnimatedObjectTrigger ResolveAnimatedTrigger(DoorLock door)
        {
            return door != null
                ? door.GetComponent<AnimatedObjectTrigger>()
                    ?? door.GetComponentInParent<AnimatedObjectTrigger>()
                    ?? door.GetComponentInChildren<AnimatedObjectTrigger>(true)
                : null;
        }

        private static bool IsUsablePathGate(AnimatedObjectTrigger animated)
        {
            if (animated == null || animated.triggerByChance || animated.triggerAnimator == null)
                return false;
            InteractTrigger trigger = animated.GetComponent<InteractTrigger>()
                ?? animated.GetComponentInParent<InteractTrigger>()
                ?? animated.GetComponentInChildren<InteractTrigger>(true);
            return trigger != null
                && trigger.interactable
                && !trigger.holdInteraction
                && !trigger.isLadder
                && (!animated.isBool || !animated.boolValue);
        }

        private static bool DoorIsOpen(DoorLock door)
        {
            if (door == null)
                return false;

            EnsureCompatibilityResolved();
            try
            {
                if (_doorOpenedField != null
                    && _doorOpenedField.GetValue(door) is bool fieldValue)
                {
                    return fieldValue;
                }
                if (_doorOpenedProperty != null
                    && _doorOpenedProperty.GetValue(door, null) is bool propertyValue)
                {
                    return propertyValue;
                }
            }
            catch (Exception e)
            {
                if (!_loggedMissingDoorState)
                {
                    _loggedMissingDoorState = true;
                    ContractsBootstrap.Log?.LogWarning(
                        $"[MoonContracts.Blacksite] Door state adapter failed: {e.Message}");
                }
            }
            return false;
        }

        private static void EnsureCompatibilityResolved()
        {
            if (_compatibilityResolved)
                return;

            _compatibilityResolved = true;
            const BindingFlags flags = BindingFlags.Public
                | BindingFlags.NonPublic
                | BindingFlags.Instance;
            _doorOpenedField = typeof(DoorLock).GetField("isDoorOpened", flags)
                ?? typeof(DoorLock).GetField("isDoorOpen", flags);
            _doorOpenedProperty = typeof(DoorLock).GetProperty("isDoorOpened", flags)
                ?? typeof(DoorLock).GetProperty("isDoorOpen", flags);
            if (_doorOpenedField == null && _doorOpenedProperty == null)
            {
                _loggedMissingDoorState = true;
                ContractsBootstrap.Log?.LogWarning(
                    "[MoonContracts.Blacksite] Door interaction adapter disabled logical-state confirmation: " +
                    "DoorLock open state member is missing.");
            }
        }

        private static void LogLockedDoorRepath(DoorLock door, Vector3 detour)
        {
            if (door == null)
                return;

            int id = door.GetInstanceID();
            if (LockedDoorLogTimes.TryGetValue(id, out float nextLogAt)
                && Time.time < nextLogAt)
            {
                return;
            }

            LockedDoorLogTimes[id] = Time.time + LockedDoorLogCooldown;
            ContractsBootstrap.Log?.LogInfo(
                $"[MoonContracts.Blacksite] Locked ordinary door '{door.gameObject.name}' blocked the route; " +
                $"unlock was refused and detour={(detour != Vector3.zero ? detour.ToString() : "unavailable")}.");
        }

        private static float EstimatePathLength(NavMeshPath path)
        {
            if (path?.corners == null || path.corners.Length < 2)
                return 0f;
            float length = 0f;
            for (int i = 1; i < path.corners.Length; i++)
                length += Vector3.Distance(path.corners[i - 1], path.corners[i]);
            return length;
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }
    }
}
