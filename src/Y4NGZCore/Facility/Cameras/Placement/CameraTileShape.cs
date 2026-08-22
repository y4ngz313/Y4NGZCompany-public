namespace Y4NGZCompany.Facility.Cameras.Placement
{
    /// <summary>
    /// Coarse shape of a dungeon tile. Split out of CameraSemanticContext and
    /// moved here with <see cref="TileShapeClassifier"/>: the interior placement
    /// layer classifies tiles too, and it is the only thing the classifier needs
    /// from the camera code.
    /// </summary>
    internal enum CameraTileShape { Room, LongStraightHallway, LShapedHallway }
}
