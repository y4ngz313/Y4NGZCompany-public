using System.Collections.Generic;

namespace Y4NGZCompany.Facility.Interior.Placement
{
    public sealed class InteriorPlacementPlan
    {
        public InteriorPlacementRole Role { get; }
        public InteriorPlacementProfile Profile { get; }
        public PlacementPose Pose { get; }
        public string FallbackTier { get; }
        public IReadOnlyList<string> ValidationReasons { get; }

        public InteriorPlacementPlan(
            InteriorPlacementRole role,
            InteriorPlacementProfile profile,
            PlacementPose pose,
            string fallbackTier,
            IReadOnlyList<string> validationReasons)
        {
            Role = role;
            Profile = profile;
            Pose = pose;
            FallbackTier = fallbackTier ?? "unknown";
            ValidationReasons = validationReasons ?? new List<string>();
        }
    }
}
