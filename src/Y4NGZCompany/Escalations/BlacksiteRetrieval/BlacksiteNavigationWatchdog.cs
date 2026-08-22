using System;
using GameNetcodeStuff;
using UnityEngine;
using UnityEngine.AI;

namespace Y4NGZCompany.Escalations.BlacksiteRetrieval
{
    internal enum BlacksiteNavigationWatchdogAction
    {
        None = 0,
        LocalRepath = 1,
        ReconsiderRoute = 2,
        Recovered = 3,
        Failed = 4,
        ForcedDisplacement = 5
    }

    internal readonly struct BlacksiteNavigationWatchdogResult
    {
        internal BlacksiteNavigationWatchdogAction Action { get; }
        internal Vector3 RecoveryPosition { get; }
        internal string Reason { get; }

        internal BlacksiteNavigationWatchdogResult(
            BlacksiteNavigationWatchdogAction action,
            Vector3 recoveryPosition,
            string reason)
        {
            Action = action;
            RecoveryPosition = recoveryPosition;
            Reason = reason ?? string.Empty;
        }

        internal static BlacksiteNavigationWatchdogResult None =>
            new BlacksiteNavigationWatchdogResult(
                BlacksiteNavigationWatchdogAction.None,
                Vector3.zero,
                string.Empty);
    }

    internal sealed class BlacksiteNavigationWatchdog
    {
        private const float SampleIntervalSeconds = 1f;
        private const float StalledSeconds = 2.5f;
        private const float ProgressThreshold = 0.35f;
        private const float GoalChangeThreshold = 2f;
        private const float ForcedDisplacementThreshold = 10f;
        private const float RecoverySampleRadius = 4f;
        private const float PlayerVisibilityRange = 24f;

        private Vector3 _goal;
        private Vector3 _lastPosition;
        private float _lastGoalDistance = float.PositiveInfinity;
        private float _lastMeaningfulProgressAt;
        private float _nextSampleAt;
        private int _failedLocalRepaths;
        private bool _hasGoal;
        private bool _reportedBoundedFailure;

        internal int FailedLocalRepaths => _failedLocalRepaths;

        internal void Reset(Vector3 goal)
        {
            _goal = goal;
            _lastPosition = Vector3.zero;
            _lastGoalDistance = float.PositiveInfinity;
            _lastMeaningfulProgressAt = Time.time;
            _nextSampleAt = Time.time + SampleIntervalSeconds;
            _failedLocalRepaths = 0;
            _hasGoal = true;
            _reportedBoundedFailure = false;
        }

        internal void Clear()
        {
            _hasGoal = false;
            _goal = Vector3.zero;
            _lastPosition = Vector3.zero;
            _lastGoalDistance = float.PositiveInfinity;
            _lastMeaningfulProgressAt = 0f;
            _nextSampleAt = 0f;
            _failedLocalRepaths = 0;
            _reportedBoundedFailure = false;
        }

        internal BlacksiteNavigationWatchdogResult Tick(
            BlacksiteSoldierAI soldier,
            NavMeshAgent agent,
            Vector3 goal,
            bool interactionActive,
            bool intentionalInteractionHold,
            bool expectedTraversalDisplacement,
            bool combatActive)
        {
            if (soldier == null || agent == null || !agent.enabled || soldier.isEnemyDead)
                return BlacksiteNavigationWatchdogResult.None;

            if (!_hasGoal || HorizontalDistance(goal, _goal) > GoalChangeThreshold)
                Reset(goal);

            if (Time.time < _nextSampleAt)
                return BlacksiteNavigationWatchdogResult.None;

            _nextSampleAt = Time.time + SampleIntervalSeconds;
            Vector3 position = soldier.transform.position;
            float goalDistance = HorizontalDistance(position, goal);
            if (_lastPosition != Vector3.zero)
            {
                float displacement = Vector3.Distance(position, _lastPosition);
                if (interactionActive
                    && !expectedTraversalDisplacement
                    && displacement >= ForcedDisplacementThreshold)
                {
                    _lastPosition = position;
                    _lastGoalDistance = goalDistance;
                    _lastMeaningfulProgressAt = Time.time;
                    return new BlacksiteNavigationWatchdogResult(
                        BlacksiteNavigationWatchdogAction.ForcedDisplacement,
                        Vector3.zero,
                        $"actor displaced {displacement:0.0}m during interaction");
                }

                if (intentionalInteractionHold)
                {
                    _lastPosition = position;
                    _lastGoalDistance = goalDistance;
                    _lastMeaningfulProgressAt = Time.time;
                    _failedLocalRepaths = 0;
                    _reportedBoundedFailure = false;
                    return BlacksiteNavigationWatchdogResult.None;
                }

                bool advancedTowardGoal = goalDistance + ProgressThreshold < _lastGoalDistance;
                bool movedMeaningfully = displacement >= ProgressThreshold
                    && goalDistance <= _lastGoalDistance + 1.5f;
                if (advancedTowardGoal || movedMeaningfully)
                {
                    _lastMeaningfulProgressAt = Time.time;
                    _failedLocalRepaths = 0;
                    _reportedBoundedFailure = false;
                }
            }

            _lastPosition = position;
            _lastGoalDistance = goalDistance;
            if (goalDistance <= Mathf.Max(0.9f, agent.stoppingDistance + 0.35f))
            {
                _lastMeaningfulProgressAt = Time.time;
                _failedLocalRepaths = 0;
                return BlacksiteNavigationWatchdogResult.None;
            }

            if (Time.time - _lastMeaningfulProgressAt < StalledSeconds)
                return BlacksiteNavigationWatchdogResult.None;

            _lastMeaningfulProgressAt = Time.time;
            _failedLocalRepaths++;
            if (_failedLocalRepaths == 1)
            {
                return new BlacksiteNavigationWatchdogResult(
                    BlacksiteNavigationWatchdogAction.LocalRepath,
                    Vector3.zero,
                    "2.5s without meaningful progress");
            }

            if (_failedLocalRepaths == 2)
            {
                return new BlacksiteNavigationWatchdogResult(
                    BlacksiteNavigationWatchdogAction.ReconsiderRoute,
                    Vector3.zero,
                    "two local repaths made no progress");
            }

            if (_failedLocalRepaths == 3
                && !combatActive
                && TryFindOffCameraRecovery(soldier, goal, out Vector3 recovery))
            {
                return new BlacksiteNavigationWatchdogResult(
                    BlacksiteNavigationWatchdogAction.Recovered,
                    recovery,
                    "third failed route attempt; off-camera nearby NavMesh recovery");
            }

            if (_reportedBoundedFailure)
                return BlacksiteNavigationWatchdogResult.None;

            _reportedBoundedFailure = true;
            return new BlacksiteNavigationWatchdogResult(
                BlacksiteNavigationWatchdogAction.Failed,
                Vector3.zero,
                combatActive
                    ? "recovery refused during combat"
                    : "no off-camera nearby NavMesh recovery was safe");
        }

        private static bool TryFindOffCameraRecovery(
            BlacksiteSoldierAI soldier,
            Vector3 goal,
            out Vector3 recovery)
        {
            recovery = Vector3.zero;
            if (soldier == null || IsVisibleToAnyLivingPlayer(soldier.transform.position))
                return false;

            Vector3 direction = goal - soldier.transform.position;
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.01f)
                direction = soldier.transform.forward;
            direction.Normalize();

            Vector3[] candidates =
            {
                soldier.transform.position + direction * 2.5f,
                soldier.transform.position + direction * 1.5f + soldier.transform.right * 1.5f,
                soldier.transform.position + direction * 1.5f - soldier.transform.right * 1.5f,
                soldier.transform.position
            };

            for (int i = 0; i < candidates.Length; i++)
            {
                if (!NavMesh.SamplePosition(
                        candidates[i],
                        out NavMeshHit hit,
                        RecoverySampleRadius,
                        NavMesh.AllAreas))
                {
                    continue;
                }

                if (Vector3.Distance(hit.position, soldier.transform.position) > RecoverySampleRadius + 1f
                    || IsVisibleToAnyLivingPlayer(hit.position))
                {
                    continue;
                }

                recovery = hit.position;
                return true;
            }

            return false;
        }

        private static bool IsVisibleToAnyLivingPlayer(Vector3 position)
        {
            PlayerControllerB[] players = StartOfRound.Instance?.allPlayerScripts;
            if (players == null)
                return false;

            for (int i = 0; i < players.Length; i++)
            {
                PlayerControllerB player = players[i];
                if (player == null || player.isPlayerDead || !player.isPlayerControlled)
                    continue;

                Transform camera = player.gameplayCamera != null
                    ? player.gameplayCamera.transform
                    : player.transform;
                if (Vector3.Distance(camera.position, position) > PlayerVisibilityRange)
                    continue;

                Vector3 target = position + Vector3.up * 1.2f;
                if (!Physics.Linecast(
                        camera.position,
                        target,
                        StartOfRound.Instance.collidersAndRoomMaskAndDefault,
                        QueryTriggerInteraction.Ignore))
                {
                    return true;
                }
            }

            return false;
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }
    }
}
