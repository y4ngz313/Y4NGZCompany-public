namespace Y4NGZCore.Modules.Objectives
{
    /// <summary>Optional geometry supplied by an objective producer. Identity is stable
    /// for the lifetime of the round; an area is a ground location, not an object box.</summary>
    public interface ISpatialObjectiveMarker
    {
        string Key { get; }
        // Opaque live object handle. Engine adapters cast it to their component
        // type; the neutral contract remains usable by off-engine consumers.
        object Target { get; }
        bool IsArea { get; }
    }
}
