using System;
using System.Collections.Generic;

namespace Y4NGZCompany.ShipSystems.Rendering
{
    /// <summary>
    /// Every offscreen render rig the Y4NGZ plugins park outside the level. Each rig is
    /// a world-space canvas plus a manually driven orthographic camera, and all
    /// of them share the UI layer, so the only thing keeping one rig's canvas
    /// out of another rig's frustum is the distance between their slots.
    /// </summary>
    /// <remarks>
    /// This lives in Y4NGZCore because the slot table is only a guarantee while every
    /// rig in the profile allocates from the same one: since #393 the CCTV monitor rig
    /// ships in LethalCCTV while the power, monitor-row, and quota rigs stay in
    /// Y4NGZCompany, and two private copies of this enum would park two rigs on the same
    /// coordinate again.
    ///
    /// Adding a rig means adding a value here. Slots are spaced by
    /// <see cref="OffscreenRigParking.SlotPitch"/>, which is wide enough that
    /// any rig inside <see cref="OffscreenRigParking.MaxHalfExtent"/> is
    /// disjoint from its neighbours by construction — a new rig cannot
    /// reintroduce the 2026-08-10 bleed by picking a bad coordinate.
    /// </remarks>
    internal enum OffscreenRigSlot
    {
        PowerFuel = 0,
        MonitorRowCard = 1,
        QuotaAnnouncement = 2,
        ProfitQuotaPanel = 3,
        DeadlinePanel = 4,

        /// <summary>
        /// One root holding both vanilla-monitor canvases. It renders on its
        /// own layer, so it was never part of the 2026-08-10 bleed, but it
        /// parked on the same coordinate as the fuel rig and only the layer
        /// choice kept them apart. A slot makes the separation deliberate.
        /// </summary>
        CctvVanillaMonitor = 5,
        BatteryWarning = 6,
        FuelChuteThruster = 7
    }

    /// <summary>
    /// Where one rig sits and how much room it occupies. The half-extents are
    /// the larger of the rig's canvas and its camera frustum, in canvas units
    /// (which equal render pixels for every rig here).
    /// </summary>
    internal readonly struct OffscreenRigPlacement
    {
        internal OffscreenRigPlacement(
            string name,
            float centerX,
            float centerY,
            float halfWidth,
            float halfHeight)
        {
            Name = name;
            CenterX = centerX;
            CenterY = centerY;
            HalfWidth = halfWidth;
            HalfHeight = halfHeight;
        }

        internal string Name { get; }
        internal float CenterX { get; }
        internal float CenterY { get; }
        internal float HalfWidth { get; }
        internal float HalfHeight { get; }
    }

    /// <summary>
    /// Disjoint parking for offscreen render rigs; kept Unity-free for
    /// regression tests.
    /// </summary>
    /// <remarks>
    /// Before 2026-08-10 each rig picked its own coordinate. The fuel rig and
    /// the monitor-row page rig both chose <c>(0, -10000, 0)</c> and the quota
    /// announcement chose <c>(240, -10000, 0)</c>, well inside the other two
    /// frustums. The fuel canvas was also the one canvas never disabled at
    /// rest, so it was composited into every page render and into the
    /// announcement render — the fuel gauge appearing inside row tiles, and
    /// the fuel readout appearing beside the reward text.
    /// </remarks>
    internal static class OffscreenRigParking
    {
        /// <summary>Height every rig parks at, far below any playable space.</summary>
        internal const float ParkingHeight = -10000f;

        /// <summary>
        /// Where the reserved band starts. Deliberately not the origin:
        /// <c>(0, -10000, 0)</c> is the obvious "park it out of the way"
        /// coordinate and is already the interior tile-template holding
        /// position, so the band starts clear of anything that picked it by
        /// default.
        /// </summary>
        internal const float SlotOrigin = 8192f;

        /// <summary>Distance between two consecutive slot centres.</summary>
        internal const float SlotPitch = 4096f;

        /// <summary>
        /// Empty space guaranteed between the extents of two neighbouring rigs.
        /// Generous on purpose: a frustum that grows by a few hundred units
        /// should not silently start sampling its neighbour.
        /// </summary>
        internal const float MinimumClearance = 1024f;

        /// <summary>
        /// The largest half-extent a rig may occupy and still be disjoint from
        /// its neighbours purely by virtue of its slot. The widest rig today is
        /// the monitor-row page at 416.
        /// </summary>
        internal const float MaxHalfExtent = (SlotPitch - MinimumClearance) * 0.5f;

        /// <summary>World X for a slot. Y is always <see cref="ParkingHeight"/>.</summary>
        internal static float SlotX(OffscreenRigSlot slot)
        {
            return SlotOrigin + (int)slot * SlotPitch;
        }

        /// <summary>
        /// Whether a rig of this size is contained by its slot. Extents are
        /// measured from the rig root, so a rig whose canvases sit at an offset
        /// passes the furthest one. Rigs check this as they build, so an
        /// oversized canvas is reported at its source rather than as corruption
        /// in someone else's render texture.
        /// </summary>
        internal static bool Fits(float extentFromRootX, float extentFromRootY)
        {
            return extentFromRootX > 0f && extentFromRootY > 0f &&
                extentFromRootX <= MaxHalfExtent && extentFromRootY <= MaxHalfExtent;
        }

        /// <summary>
        /// The live layout, as the rigs actually build themselves. Half-extents
        /// are the larger of canvas and frustum: the page rig's canvas widens
        /// to a full visible row (832) and its camera aspect widens with it,
        /// so both are 416.
        /// </summary>
        internal static OffscreenRigPlacement[] CurrentPlacements()
        {
            return new[]
            {
                Place(OffscreenRigSlot.PowerFuel, 256f, 192f),
                Place(OffscreenRigSlot.MonitorRowCard, 416f, 96f),
                Place(OffscreenRigSlot.QuotaAnnouncement, 384f, 216f),
                Place(OffscreenRigSlot.ProfitQuotaPanel, 256f, 192f),
                Place(OffscreenRigSlot.DeadlinePanel, 256f, 192f),

                // Two 768x432 canvases on one root, the second offset by
                // 1024, so the furthest edge is 1408 from the root.
                Place(OffscreenRigSlot.CctvVanillaMonitor, 1408f, 216f),
                Place(OffscreenRigSlot.BatteryWarning, 256f, 128f),
                Place(OffscreenRigSlot.FuelChuteThruster, 2f, 2f)
            };
        }

        private static OffscreenRigPlacement Place(
            OffscreenRigSlot slot,
            float halfWidth,
            float halfHeight)
        {
            return new OffscreenRigPlacement(
                slot.ToString(),
                SlotX(slot),
                ParkingHeight,
                halfWidth,
                halfHeight);
        }

        /// <summary>
        /// Finds the first pair of rigs close enough that one's canvas can land
        /// inside the other's frustum. Two rigs are safe when they are clear of
        /// each other on at least one axis.
        /// </summary>
        internal static bool TryFindConflict(
            IReadOnlyList<OffscreenRigPlacement> placements,
            float minimumClearance,
            out string detail)
        {
            detail = null;
            if (placements == null)
                return false;

            for (int i = 0; i < placements.Count; i++)
            {
                for (int j = i + 1; j < placements.Count; j++)
                {
                    OffscreenRigPlacement a = placements[i];
                    OffscreenRigPlacement b = placements[j];
                    float requiredX = a.HalfWidth + b.HalfWidth + minimumClearance;
                    float requiredY = a.HalfHeight + b.HalfHeight + minimumClearance;
                    float gapX = Math.Abs(a.CenterX - b.CenterX);
                    float gapY = Math.Abs(a.CenterY - b.CenterY);
                    if (gapX >= requiredX || gapY >= requiredY)
                        continue;

                    detail =
                        $"'{a.Name}' and '{b.Name}' are not separated: " +
                        $"x gap {gapX:0.###} needs {requiredX:0.###}, " +
                        $"y gap {gapY:0.###} needs {requiredY:0.###}";
                    return true;
                }
            }

            return false;
        }
    }
}
