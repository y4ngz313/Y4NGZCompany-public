namespace Y4NGZCompany.Contracts.ObjectiveHints
{
    /// <summary>
    /// Which objective cue put an outline up. Each owner keeps its own requests; one Core outline effect on
    /// a hidden child of the gameplay camera draws both owners' outlines as one halo, so the pity window and
    /// a first-sight outline can be on screen at once without either drawing over the other.
    /// </summary>
    internal enum ObjectiveOutlineOwner
    {
        /// <summary>The pity window's outline, held for the window.</summary>
        Pity,
        /// <summary>The brief outline on a first-sighted side objective.</summary>
        FirstSight
    }

    /// <summary>Sizes the per-owner tables indexed by <see cref="ObjectiveOutlineOwner"/>, and names the hint's colour.</summary>
    internal static class ObjectiveOutlineOwners
    {
        internal const int Count = (int)ObjectiveOutlineOwner.FirstSight + 1;

        /// <summary>Core's outline channel every objective hint draws on: 2, Blue.</summary>
        internal const int HintChannel = 2;
    }
}
