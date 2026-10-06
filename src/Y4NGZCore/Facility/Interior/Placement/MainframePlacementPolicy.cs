using System;

namespace Y4NGZCompany.Facility.Interior.Placement
{
    // Shared by synchronous and budgeted Engine A searches. Only opted-in mainframes
    // use this ladder; the final rung is the explicitly approved unsafe exception.
    internal static class MainframePlacementPolicy
    {
        internal const string Garage = "mainframe:garage";
        internal const string Strict = "mainframe:strict";
        internal const string GarageRelaxed = "mainframe:garage-relaxed";
        internal const string RelaxedRoom = "mainframe:relaxed-1";
        internal const string RelaxedSmallRoom = "mainframe:relaxed-2";
        internal const string LastResort = "mainframe:last-resort";

        internal static bool IsMainframeTier(string tier) => tier != null && tier.StartsWith("mainframe:", StringComparison.Ordinal);
        internal static bool IsUnsafeTier(string tier) => tier != null && tier.StartsWith(LastResort, StringComparison.Ordinal);
        internal static bool IsGarageTier(string tier) => tier != null && tier.StartsWith(Garage, StringComparison.Ordinal);

        internal static string RoomRejection(float area, bool isRoom, int usedDoorways, string tier)
        {
            if (!IsMainframeTier(tier) || IsUnsafeTier(tier) || IsGarageTier(tier))
                return null;
            if (!isRoom)
                return "tile-not-room";
            float minimum = tier.StartsWith(RelaxedSmallRoom, StringComparison.Ordinal) ? 30f : 50f;
            if (area < minimum)
                return "tile-area";
            if (tier.StartsWith(Strict, StringComparison.Ordinal) && usedDoorways != 1)
                return "tile-not-dead-end";
            return null;
        }
    }
}
