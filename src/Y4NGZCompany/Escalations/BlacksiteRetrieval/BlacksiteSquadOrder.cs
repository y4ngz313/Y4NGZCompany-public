using UnityEngine;

namespace Y4NGZCompany.Escalations.BlacksiteRetrieval
{
    internal enum BlacksiteSoldierTacticalRole : byte
    {
        Leader = 0,
        Pointman = 1,
        Rifleman = 2,
        Support = 3,
        RearGuard = 4
    }

    internal enum BlacksiteSquadOrderKind : byte
    {
        Deploy = 0,
        Infiltrate = 1,
        ApproachObjective = 2,
        OverrideObjective = 3,
        InspectObjective = 4,
        TrackDrive = 5,
        RecoverDrive = 6,
        Contact = 7,
        SearchLastKnown = 8,
        EscortCarrier = 9,
        Extract = 10,
        Board = 11,
        Hold = 12
    }

    internal enum BlacksiteFormationKind : byte
    {
        LooseWedge = 0,
        StaggeredColumn = 1,
        SpreadSecurity = 2,
        InteractionStack = 3,
        SearchSectors = 4,
        EscortDiamond = 5,
        BoardingColumn = 6
    }

    internal readonly struct BlacksiteSquadOrder
    {
        internal int Sequence { get; }
        internal BlacksiteSquadOrderKind Kind { get; }
        internal BlacksiteFormationKind Formation { get; }
        internal Vector3 Anchor { get; }
        internal Vector3 Forward { get; }
        internal float Confidence { get; }
        internal float UncertaintyRadius { get; }
        internal bool ExactContact { get; }
        internal bool HasAssignedSweepPoint { get; }
        internal Vector3 AssignedSweepPoint { get; }

        internal BlacksiteSquadOrder(
            int sequence,
            BlacksiteSquadOrderKind kind,
            BlacksiteFormationKind formation,
            Vector3 anchor,
            Vector3 forward,
            float confidence = 0f,
            float uncertaintyRadius = 0f,
            bool exactContact = false,
            bool hasAssignedSweepPoint = false,
            Vector3 assignedSweepPoint = default)
        {
            Sequence = sequence;
            Kind = kind;
            Formation = formation;
            Anchor = anchor;
            Forward = forward.sqrMagnitude > 0.001f ? forward.normalized : Vector3.forward;
            Confidence = Mathf.Clamp01(confidence);
            UncertaintyRadius = Mathf.Max(0f, uncertaintyRadius);
            ExactContact = exactContact;
            HasAssignedSweepPoint = hasAssignedSweepPoint;
            AssignedSweepPoint = assignedSweepPoint;
        }
    }

    internal readonly struct BlacksiteMemberOrder
    {
        internal BlacksiteSquadOrder SquadOrder { get; }
        internal Vector3 Destination { get; }
        internal Vector3 PreferredFacing { get; }
        internal float SeparationRadius { get; }
        internal float ArrivalTolerance { get; }
        internal bool IsInteractionOperator { get; }
        internal bool HasAssignedSweepPoint { get; }
        internal Vector3 AssignedSweepPoint { get; }

        internal BlacksiteMemberOrder(
            BlacksiteSquadOrder squadOrder,
            Vector3 destination,
            Vector3 preferredFacing,
            float separationRadius,
            float arrivalTolerance,
            bool isInteractionOperator)
        {
            SquadOrder = squadOrder;
            Destination = destination;
            PreferredFacing = preferredFacing;
            SeparationRadius = separationRadius;
            ArrivalTolerance = arrivalTolerance;
            IsInteractionOperator = isInteractionOperator;
            HasAssignedSweepPoint = squadOrder.HasAssignedSweepPoint;
            AssignedSweepPoint = squadOrder.AssignedSweepPoint;
        }
    }
}
