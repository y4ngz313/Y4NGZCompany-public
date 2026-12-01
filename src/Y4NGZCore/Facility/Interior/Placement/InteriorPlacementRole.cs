namespace Y4NGZCompany.Facility.Interior.Placement
{
    public enum InteriorPlacementRole
    {
        MainframeStandingBackToWall,
        AlarmWallMounted,
        VaultWallOrFloorSafe,
        EntranceCamera,
        SupportCoverageCamera,
        GenericWallFixture,
        GenericCeilingFixture,
        BreachRoomProp,
        LargeFloorFixtureBackToWall,
        /// <summary>
        /// A prop that stands clear of every wall near the middle of a real room, reachable from a
        /// doorway on foot (docs/interior-placement/20-free-standing-floor-prop-placement.md).
        /// </summary>
        FreeStandingFloorProp,
    }
}
