using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Contracts.ShadowRaid;
using Y4NGZCompany.Contracts._Shared;
namespace Y4NGZCompany.Escalations.BlacksiteRetrieval
{
    internal sealed class BlacksiteObjectiveInteraction
    {
        internal const float ShippingContainerOverrideSeconds = 10f;
        internal const float InternalCacheOverrideSeconds = 6f;
        private const float InterruptedProgressHoldSeconds = 3f;
        private const float InterruptedProgressDecayPerSecond = 0.5f;
        private const float OverrideUseRange = 1.7f;
        private const float OverrideStoppingDistance = 0.3f;
        private const float AlignSeconds = 0.45f;
        private const float ConfirmSeconds = 2f;
        private const float ApproachRefreshSeconds = 0.22f;
        private const float GestureRefreshSeconds = 1.8f;

        private sealed class OverrideProgress
        {
            internal float ProgressSeconds;
            internal float LastUpdatedAt;
            internal float InterruptedAt;
            internal ulong ActiveOwner;
        }

        private sealed class ObjectiveContext
        {
            internal BlacksiteRetrievalMissionController Mission;
            internal BreachContainerController Container;
            internal ShadowRaidCargoCrate Cache;
            internal OverrideProgress Progress;
            internal float LastProgressTickAt;
            internal float NextGestureAt;
        }

        private static readonly Dictionary<int, OverrideProgress> ProgressByTarget =
            new Dictionary<int, OverrideProgress>();

        private readonly BlacksiteInteractionCoordinator _coordinator;
        private readonly BlacksiteSoldierAI _soldier;
        private readonly NavMeshAgent _agent;
        private float _nextApproachRefreshAt;

        internal BlacksiteObjectiveInteraction(
            BlacksiteInteractionCoordinator coordinator,
            BlacksiteSoldierAI soldier,
            NavMeshAgent agent)
        {
            _coordinator = coordinator;
            _soldier = soldier;
            _agent = agent;
        }

        internal static void ResetRoundProgress()
        {
            ProgressByTarget.Clear();
        }

        internal bool TryResolvePendingObjective(
            BlacksiteRetrievalMissionController mission,
            out object target,
            out BlacksiteInteractionKind kind,
            out Vector3 destination)
        {
            target = null;
            kind = BlacksiteInteractionKind.None;
            destination = Vector3.zero;
            if (mission == null
                || mission.IsTerminal
                || mission.Contract != MoonContractType.ShadowRaid
                || mission.DriveState != BlacksiteHardDriveState.AtExpectedTarget)
            {
                return false;
            }

            BreachContainerController container =
                BreachContainerController.FindByNetworkId(mission.ExpectedTargetNetworkId);
            if (container != null && !container.IsOpen)
            {
                target = container;
                kind = BlacksiteInteractionKind.ContainerOverride;
                destination = ResolveNavMeshPosition(container.LockAnchor.position, 4f);
                return true;
            }

            ShadowRaidCargoCrate cache = ResolveCache(mission.SecondaryTargetNetworkId);
            if (cache != null && !cache.Opened)
            {
                target = cache;
                kind = BlacksiteInteractionKind.CacheOverride;
                destination = ResolveNavMeshPosition(cache.InteractionPosition, 4f);
                return true;
            }

            return false;
        }

        internal bool TryCreateTask(
            BlacksiteRetrievalMissionController mission,
            object target,
            BlacksiteInteractionKind kind,
            Vector3 destination,
            out BlacksiteInteractionTask task)
        {
            task = null;
            if (mission == null
                || target == null
                || mission.Contract != MoonContractType.ShadowRaid
                || (kind != BlacksiteInteractionKind.ContainerOverride
                    && kind != BlacksiteInteractionKind.CacheOverride))
            {
                return false;
            }

            BreachContainerController container = target as BreachContainerController;
            ShadowRaidCargoCrate cache = target as ShadowRaidCargoCrate;
            if (container == null && cache == null)
                return false;

            float duration = kind == BlacksiteInteractionKind.ContainerOverride
                ? ShippingContainerOverrideSeconds
                : InternalCacheOverrideSeconds;
            string label = kind == BlacksiteInteractionKind.ContainerOverride
                ? $"shipping-container override '{container.gameObject.name}'"
                : $"internal-cache override '{cache.gameObject.name}'";
            OverrideProgress progress = GetProgress(target);
            ApplyHeldProgressDecay(progress);
            task = new BlacksiteInteractionTask(
                kind,
                target,
                destination,
                destination,
                label)
            {
                AlignPosition = kind == BlacksiteInteractionKind.ContainerOverride
                    ? container.LockAnchor.position
                    : cache.InteractionPosition,
                ConfirmPosition = destination,
                RequiredSeconds = duration,
                ProgressSeconds = Mathf.Clamp(progress.ProgressSeconds, 0f, duration),
                Deadline = Time.time + duration + 20f,
                Context = new ObjectiveContext
                {
                    Mission = mission,
                    Container = container,
                    Cache = cache,
                    Progress = progress,
                    LastProgressTickAt = Time.time,
                    NextGestureAt = 0f
                }
            };
            mission.MarkOverridingServer();
            return true;
        }

        internal BlacksiteInteractionTickResult Tick(
            BlacksiteInteractionTask task,
            out Vector3 issuedDestination)
        {
            issuedDestination = task != null ? task.ApproachPosition : _soldier.transform.position;
            if (task == null || !(task.Context is ObjectiveContext context))
                return BlacksiteInteractionTickResult.Failed;
            if (_soldier == null
                || _soldier.IsWorldInteractionInterrupted
                || context.Mission == null
                || context.Mission.IsTerminal
                || context.Mission.Contract != MoonContractType.ShadowRaid)
            {
                Interrupt(task, "operator invalid, interrupted, or mission ended");
                return BlacksiteInteractionTickResult.Failed;
            }

            if (TargetAlreadyOpen(context))
            {
                context.Progress.ProgressSeconds = task.RequiredSeconds;
                context.Progress.ActiveOwner = 0UL;
                context.Mission.MarkInspectingServer();
                task.TransitionTo(BlacksiteInteractionPhase.Complete);
                return BlacksiteInteractionTickResult.Complete;
            }

            if (!_coordinator.TryAcquireReservation(task, out Vector3 queuePosition))
            {
                if (context.Progress.ActiveOwner == _coordinator.OwnerToken)
                    SaveInterruptedProgress(task, context);
                task.TransitionTo(BlacksiteInteractionPhase.Queued);
                issuedDestination = queuePosition;
                _soldier.IssueRawAgentDestination(queuePosition);
                return BlacksiteInteractionTickResult.Running;
            }

            _coordinator.RenewReservation(task);
            context.Progress.ActiveOwner = _coordinator.OwnerToken;
            if (task.Phase == BlacksiteInteractionPhase.Reserved
                || task.Phase == BlacksiteInteractionPhase.Queued)
            {
                ApplyHeldProgressDecay(context.Progress);
                task.ProgressSeconds = Mathf.Clamp(
                    context.Progress.ProgressSeconds,
                    0f,
                    task.RequiredSeconds);
                context.LastProgressTickAt = Time.time;
                task.TransitionTo(BlacksiteInteractionPhase.Approach);
            }

            switch (task.Phase)
            {
                case BlacksiteInteractionPhase.Approach:
                    _soldier.OverrideWorldInteractionStoppingDistance(OverrideStoppingDistance);
                    issuedDestination = task.ApproachPosition;
                    if (Time.time >= _nextApproachRefreshAt)
                    {
                        _nextApproachRefreshAt = Time.time + ApproachRefreshSeconds;
                        _soldier.IssueRawAgentDestination(task.ApproachPosition);
                    }

                    if (HorizontalDistance(_soldier.transform.position, task.AlignPosition) > OverrideUseRange)
                    {
                        if (Time.time >= task.Deadline)
                        {
                            SaveInterruptedProgress(task, context);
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
                    _soldier.StopForWorldInteraction(0.15f);
                    _soldier.FaceWorldInteraction(task.AlignPosition);
                    if (!task.GesturePlayed)
                    {
                        task.GesturePlayed = true;
                        _soldier.PlayWorldInteractionGesture();
                    }
                    if (Time.time - task.PhaseStartedAt < AlignSeconds)
                        return BlacksiteInteractionTickResult.Running;
                    context.LastProgressTickAt = Time.time;
                    context.NextGestureAt = Time.time + GestureRefreshSeconds;
                    task.TransitionTo(BlacksiteInteractionPhase.Perform);
                    return BlacksiteInteractionTickResult.Running;

                case BlacksiteInteractionPhase.Perform:
                    _soldier.StopForWorldInteraction(0.2f);
                    _soldier.FaceWorldInteraction(task.AlignPosition);
                    float elapsed = Mathf.Clamp(
                        Time.time - context.LastProgressTickAt,
                        0f,
                        0.5f);
                    context.LastProgressTickAt = Time.time;
                    task.ProgressSeconds = Mathf.Min(
                        task.RequiredSeconds,
                        task.ProgressSeconds + elapsed);
                    context.Progress.ProgressSeconds = task.ProgressSeconds;
                    context.Progress.LastUpdatedAt = Time.time;
                    context.Progress.InterruptedAt = 0f;

                    if (Time.time >= context.NextGestureAt)
                    {
                        context.NextGestureAt = Time.time + GestureRefreshSeconds;
                        _soldier.PlayWorldInteractionGesture();
                    }

                    if (task.ProgressSeconds + 0.001f < task.RequiredSeconds)
                        return BlacksiteInteractionTickResult.Running;

                    if (!CompleteOverride(context))
                    {
                        SaveInterruptedProgress(task, context);
                        task.TransitionTo(BlacksiteInteractionPhase.Failed);
                        return BlacksiteInteractionTickResult.Failed;
                    }

                    task.OperationIssued = true;
                    task.Deadline = Time.time + ConfirmSeconds;
                    task.TransitionTo(BlacksiteInteractionPhase.Confirm);
                    return BlacksiteInteractionTickResult.Running;

                case BlacksiteInteractionPhase.Confirm:
                    _soldier.StopForWorldInteraction(0.1f);
                    if (TargetAlreadyOpen(context))
                    {
                        context.Progress.ProgressSeconds = task.RequiredSeconds;
                        context.Progress.ActiveOwner = 0UL;
                        context.Mission.MarkInspectingServer();
                        task.TransitionTo(BlacksiteInteractionPhase.Complete);
                        return BlacksiteInteractionTickResult.Complete;
                    }

                    if (Time.time < task.Deadline)
                        return BlacksiteInteractionTickResult.Running;
                    SaveInterruptedProgress(task, context);
                    task.TransitionTo(BlacksiteInteractionPhase.Failed);
                    return BlacksiteInteractionTickResult.Failed;
            }

            return BlacksiteInteractionTickResult.Failed;
        }

        internal void Interrupt(BlacksiteInteractionTask task, string reason)
        {
            if (task == null || !(task.Context is ObjectiveContext context))
                return;

            SaveInterruptedProgress(task, context);
            context.Mission?.MarkApproachingExpectedDriveServer();
            ContractsBootstrap.Log?.LogInfo(
                $"[MoonContracts.Blacksite] Objective override interrupted: target='{task.Label}', " +
                $"progress={task.ProgressSeconds:0.0}/{task.RequiredSeconds:0.0}s, " +
                $"hold={InterruptedProgressHoldSeconds:0.0}s, reason={reason}.");
        }

        private bool CompleteOverride(ObjectiveContext context)
        {
            if (context.Container != null)
                return context.Container.TryOpenFromBlacksiteOverrideServer(context.Mission);
            if (context.Cache != null)
                return context.Cache.TryOpenFromBlacksiteOverrideServer(context.Mission);
            return false;
        }

        private static bool TargetAlreadyOpen(ObjectiveContext context)
        {
            if (context == null)
                return false;
            if (context.Container != null)
                return context.Container.IsOpen;
            return context.Cache != null && context.Cache.Opened;
        }

        private static OverrideProgress GetProgress(object target)
        {
            int key = RuntimeHelpers.GetHashCode(target);
            if (!ProgressByTarget.TryGetValue(key, out OverrideProgress progress))
            {
                progress = new OverrideProgress
                {
                    LastUpdatedAt = Time.time
                };
                ProgressByTarget[key] = progress;
            }
            return progress;
        }

        private static void ApplyHeldProgressDecay(OverrideProgress progress)
        {
            if (progress == null || progress.ActiveOwner != 0UL || progress.InterruptedAt <= 0f)
                return;

            float decayElapsed = Mathf.Max(
                0f,
                Time.time - progress.InterruptedAt - InterruptedProgressHoldSeconds);
            if (decayElapsed <= 0f)
                return;

            progress.ProgressSeconds = Mathf.Max(
                0f,
                progress.ProgressSeconds - decayElapsed * InterruptedProgressDecayPerSecond);
            progress.InterruptedAt = Time.time - InterruptedProgressHoldSeconds;
            progress.LastUpdatedAt = Time.time;
        }

        private static void SaveInterruptedProgress(
            BlacksiteInteractionTask task,
            ObjectiveContext context)
        {
            if (task == null || context?.Progress == null)
                return;
            context.Progress.ProgressSeconds = Mathf.Clamp(
                task.ProgressSeconds,
                0f,
                task.RequiredSeconds);
            context.Progress.LastUpdatedAt = Time.time;
            context.Progress.InterruptedAt = Time.time;
            context.Progress.ActiveOwner = 0UL;
        }

        private static ShadowRaidCargoCrate ResolveCache(ulong networkObjectId)
        {
            NetworkManager manager = NetworkManager.Singleton;
            if (networkObjectId != 0UL
                && manager?.SpawnManager?.SpawnedObjects != null
                && manager.SpawnManager.SpawnedObjects.TryGetValue(
                    networkObjectId,
                    out NetworkObject networkObject)
                && networkObject != null)
            {
                return networkObject.GetComponent<ShadowRaidCargoCrate>();
            }
            return null;
        }

        private static Vector3 ResolveNavMeshPosition(Vector3 position, float radius)
        {
            return NavMesh.SamplePosition(position, out NavMeshHit hit, radius, NavMesh.AllAreas)
                ? hit.position
                : position;
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }
    }
}
