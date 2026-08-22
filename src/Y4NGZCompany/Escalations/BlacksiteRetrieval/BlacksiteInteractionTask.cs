using UnityEngine;

namespace Y4NGZCompany.Escalations.BlacksiteRetrieval
{
    internal enum BlacksiteInteractionKind
    {
        None = 0,
        Door = 1,
        Entrance = 2,
        InternalTeleport = 3,
        Elevator = 4,
        ContainerOverride = 5,
        CacheOverride = 6
    }

    internal enum BlacksiteInteractionPhase
    {
        None = 0,
        Reserved = 1,
        Queued = 2,
        Approach = 3,
        Align = 4,
        Perform = 5,
        Confirm = 6,
        Repath = 7,
        Complete = 8,
        Failed = 9
    }

    internal enum BlacksiteInteractionTickResult
    {
        Inactive = 0,
        Running = 1,
        Complete = 2,
        Repath = 3,
        Failed = 4
    }

    internal enum BlacksiteSmartPathStepKind
    {
        None = 0,
        Position = 1,
        InternalTeleport = 2,
        Entrance = 3,
        Elevator = 4
    }

    internal sealed class BlacksiteInteractionTask
    {
        internal BlacksiteInteractionKind Kind { get; }
        internal object Target { get; }
        internal object Context { get; set; }
        internal Vector3 ApproachPosition { get; set; }
        internal Vector3 AlignPosition { get; set; }
        internal Vector3 ConfirmPosition { get; set; }
        internal Vector3 FinalDestination { get; set; }
        internal BlacksiteInteractionPhase Phase { get; private set; }
        internal float CreatedAt { get; }
        internal float PhaseStartedAt { get; private set; }
        internal float Deadline { get; set; }
        internal float ProgressSeconds { get; set; }
        internal float RequiredSeconds { get; set; }
        internal int FailureCount { get; set; }
        internal bool GesturePlayed { get; set; }
        internal bool OperationIssued { get; set; }
        internal string Label { get; }

        internal bool IsTerminal => Phase == BlacksiteInteractionPhase.Complete
            || Phase == BlacksiteInteractionPhase.Failed;

        internal BlacksiteInteractionTask(
            BlacksiteInteractionKind kind,
            object target,
            Vector3 approachPosition,
            Vector3 finalDestination,
            string label)
        {
            Kind = kind;
            Target = target;
            ApproachPosition = approachPosition;
            AlignPosition = approachPosition;
            ConfirmPosition = approachPosition;
            FinalDestination = finalDestination;
            Label = string.IsNullOrWhiteSpace(label) ? kind.ToString() : label;
            CreatedAt = Time.time;
            PhaseStartedAt = Time.time;
            Phase = BlacksiteInteractionPhase.Reserved;
        }

        internal void TransitionTo(BlacksiteInteractionPhase phase)
        {
            if (Phase == phase)
                return;

            Phase = phase;
            PhaseStartedAt = Time.time;
        }
    }

    internal readonly struct BlacksiteSmartPathStep
    {
        internal BlacksiteSmartPathStepKind Kind { get; }
        internal Vector3 Position { get; }
        internal EntranceTeleport Entrance { get; }
        internal Transform InternalDestination { get; }
        internal object ElevatorFloor { get; }
        internal bool CanActivate { get; }

        private BlacksiteSmartPathStep(
            BlacksiteSmartPathStepKind kind,
            Vector3 position,
            EntranceTeleport entrance,
            Transform internalDestination,
            object elevatorFloor,
            bool canActivate)
        {
            Kind = kind;
            Position = position;
            Entrance = entrance;
            InternalDestination = internalDestination;
            ElevatorFloor = elevatorFloor;
            CanActivate = canActivate;
        }

        internal static BlacksiteSmartPathStep PositionStep(Vector3 position)
        {
            return new BlacksiteSmartPathStep(
                BlacksiteSmartPathStepKind.Position,
                position,
                null,
                null,
                null,
                false);
        }

        internal static BlacksiteSmartPathStep EntranceStep(
            Vector3 position,
            EntranceTeleport entrance,
            bool canActivate)
        {
            return new BlacksiteSmartPathStep(
                BlacksiteSmartPathStepKind.Entrance,
                position,
                entrance,
                null,
                null,
                canActivate);
        }

        internal static BlacksiteSmartPathStep InternalTeleportStep(
            Vector3 position,
            Transform destination,
            bool canActivate)
        {
            return new BlacksiteSmartPathStep(
                BlacksiteSmartPathStepKind.InternalTeleport,
                position,
                null,
                destination,
                null,
                canActivate);
        }

        internal static BlacksiteSmartPathStep ElevatorStep(
            Vector3 position,
            object floor,
            bool canActivate)
        {
            return new BlacksiteSmartPathStep(
                BlacksiteSmartPathStepKind.Elevator,
                position,
                null,
                null,
                floor,
                canActivate);
        }
    }
}
