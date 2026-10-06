using System;
using UnityEngine;
using Y4NGZCompany.Facility.Interior.Placement;

namespace Y4NGZCompany.Facility.Interior
{
    internal enum InteriorSelectionProfile
    {
        Generic,
        ShadowRaid
    }

    /// <summary>
    /// Where a candidate tile lands in Engine A's ranked ladder (#686). Lower is better. A tile
    /// that fails a hard gate (area, NavMesh, entrance reachability) is <see cref="Rejected"/>
    /// and never selectable; everything else is ranked room-before-transit, then
    /// gates-passed-before-gates-missed, then by score. The distance/depth/doorway gates used to
    /// reject outright, which on the 2026-09-03 Test 3 layout threw away every real room and left
    /// only corridor junctions; they now decide the tier a room sits in, not whether it exists.
    /// </summary>
    internal enum InteriorCandidateTier
    {
        RoomStrict = 0,
        RoomRelaxed = 1,
        TransitStrict = 2,
        TransitRelaxed = 3,
        Rejected = 4
    }

    /// <summary>Everything Engine A measures about a tile before it decides.</summary>
    internal readonly struct InteriorCandidateMetrics
    {
        internal readonly float Area;
        internal readonly TileRoomVerdict RoomVerdict;
        internal readonly bool HasNavMesh;
        internal readonly bool Reachable;
        internal readonly float NormalizedDepth;
        internal readonly float NormalizedBranchDepth;
        internal readonly float PathDistance;
        internal readonly float HorizontalDistance;
        internal readonly int DoorwayCount;
        internal readonly bool IsOnMainPath;

        internal InteriorCandidateMetrics(
            float area,
            TileRoomVerdict roomVerdict,
            bool hasNavMesh,
            bool reachable,
            float normalizedDepth,
            float normalizedBranchDepth,
            float pathDistance,
            float horizontalDistance,
            int doorwayCount,
            bool isOnMainPath)
        {
            Area = area;
            RoomVerdict = roomVerdict;
            HasNavMesh = hasNavMesh;
            Reachable = reachable;
            NormalizedDepth = normalizedDepth;
            NormalizedBranchDepth = normalizedBranchDepth;
            PathDistance = pathDistance;
            HorizontalDistance = horizontalDistance;
            DoorwayCount = doorwayCount;
            IsOnMainPath = isOnMainPath;
        }
    }

    internal readonly struct InteriorCandidateVerdict
    {
        internal readonly InteriorCandidateTier Tier;

        /// <summary>Base score: distance, depth, area, and doorway terms. Higher is better.</summary>
        internal readonly float Score;

        /// <summary>
        /// How far the soft gates were missed, in score units. Zero when every soft gate passed.
        /// Subtracted from <see cref="Score"/> inside a relaxed tier so the room closest to
        /// passing ranks first.
        /// </summary>
        internal readonly float SoftShortfall;

        internal readonly string Reason;

        internal InteriorCandidateVerdict(InteriorCandidateTier tier, float score, float softShortfall, string reason)
        {
            Tier = tier;
            Score = score;
            SoftShortfall = softShortfall;
            Reason = reason ?? string.Empty;
        }

        internal bool Selectable => Tier != InteriorCandidateTier.Rejected;
        internal bool PassedAllGates => Tier == InteriorCandidateTier.RoomStrict;
        internal float RankScore => Score - SoftShortfall;
    }

    internal readonly struct InteriorCandidateRules
    {
        internal readonly float MinArea;
        internal readonly float MinDepth;
        internal readonly float MinBranchDepth;
        internal readonly float AbsoluteMinBranchDepth;
        internal readonly float MinPathDistance;
        internal readonly float MinHorizontalDistance;
        internal readonly int MinDoorways;
        internal readonly int MaxDoorways;
        internal readonly float HorizontalWeight;
        internal readonly float DepthWeight;
        internal readonly float BranchWeight;
        internal readonly float AreaWeight;
        internal readonly float BranchRoomBonus;
        internal readonly float MainPathPenalty;
        internal readonly float LowDoorwayBonus;
        internal readonly float ExtraDoorwayPenalty;

        internal InteriorCandidateRules(
            float minArea,
            float minDepth,
            float minBranchDepth,
            float absoluteMinBranchDepth,
            float minPathDistance,
            float minHorizontalDistance,
            int minDoorways,
            int maxDoorways,
            float horizontalWeight,
            float depthWeight,
            float branchWeight,
            float areaWeight,
            float branchRoomBonus,
            float mainPathPenalty,
            float lowDoorwayBonus,
            float extraDoorwayPenalty)
        {
            MinArea = minArea;
            MinDepth = minDepth;
            MinBranchDepth = minBranchDepth;
            AbsoluteMinBranchDepth = absoluteMinBranchDepth;
            MinPathDistance = minPathDistance;
            MinHorizontalDistance = minHorizontalDistance;
            MinDoorways = minDoorways;
            MaxDoorways = maxDoorways;
            HorizontalWeight = horizontalWeight;
            DepthWeight = depthWeight;
            BranchWeight = branchWeight;
            AreaWeight = areaWeight;
            BranchRoomBonus = branchRoomBonus;
            MainPathPenalty = mainPathPenalty;
            LowDoorwayBonus = lowDoorwayBonus;
            ExtraDoorwayPenalty = extraDoorwayPenalty;
        }

        internal const float GenericMinTileArea = 28f;

        internal static InteriorCandidateRules Create(InteriorSelectionProfile profile)
        {
            switch (profile)
            {
                case InteriorSelectionProfile.ShadowRaid:
                    return new InteriorCandidateRules(
                        minArea: 44f,
                        minDepth: 0.55f,
                        minBranchDepth: 0.28f,
                        absoluteMinBranchDepth: 0.12f,
                        minPathDistance: 95f,
                        minHorizontalDistance: 48f,
                        minDoorways: 1,
                        maxDoorways: 4,
                        horizontalWeight: 0.6f,
                        depthWeight: 430f,
                        branchWeight: 260f,
                        areaWeight: 0.28f,
                        branchRoomBonus: 130f,
                        mainPathPenalty: -180f,
                        lowDoorwayBonus: 35f,
                        extraDoorwayPenalty: 26f);
                default:
                    return new InteriorCandidateRules(
                        minArea: GenericMinTileArea,
                        minDepth: 0.22f,
                        minBranchDepth: 0f,
                        absoluteMinBranchDepth: 0f,
                        minPathDistance: 30f,
                        minHorizontalDistance: 18f,
                        minDoorways: 0,
                        maxDoorways: 6,
                        horizontalWeight: 0.55f,
                        depthWeight: 240f,
                        branchWeight: 150f,
                        areaWeight: 0.25f,
                        branchRoomBonus: 70f,
                        mainPathPenalty: -20f,
                        lowDoorwayBonus: 35f,
                        extraDoorwayPenalty: 18f);
            }
        }
    }

    /// <summary>
    /// Pure gate and ranking logic behind <see cref="InteriorAnchorService"/>'s room scan. No
    /// Unity or DunGen calls, so the regression can replay a logged dungeon through it.
    /// </summary>
    internal static class InteriorCandidateGates
    {
        internal static float Score(in InteriorCandidateRules rules, in InteriorCandidateMetrics m)
        {
            return m.PathDistance
                   + m.HorizontalDistance * rules.HorizontalWeight
                   + m.NormalizedDepth * rules.DepthWeight
                   + m.NormalizedBranchDepth * rules.BranchWeight
                   + m.Area * rules.AreaWeight
                   + (!m.IsOnMainPath ? rules.BranchRoomBonus : rules.MainPathPenalty)
                   + (m.DoorwayCount <= 2 ? rules.LowDoorwayBonus : 0f)
                   - Mathf.Max(0, m.DoorwayCount - 3) * rules.ExtraDoorwayPenalty;
        }

        internal static InteriorCandidateVerdict Evaluate(
            InteriorSelectionProfile profile,
            in InteriorCandidateRules rules,
            in InteriorCandidateMetrics m)
        {
            float score = Score(rules, m);

            // Hard gates: a tile that fails one cannot host anything, whatever its kind.
            if (m.Area < rules.MinArea)
                return new InteriorCandidateVerdict(InteriorCandidateTier.Rejected, score, 0f, $"area {m.Area:0.0} < {rules.MinArea:0.0}");
            if (!m.HasNavMesh)
                return new InteriorCandidateVerdict(InteriorCandidateTier.Rejected, score, 0f, "no nearby NavMesh");

            // Scoring rewards distance from the entrance, so a sealed tile with its own NavMesh
            // island would otherwise win outright on the euclidean fallback distance.
            if (!m.Reachable)
                return new InteriorCandidateVerdict(InteriorCandidateTier.Rejected, score, 0f, "unreachable from entrance");

            // Soft gates: each miss is measured, not fatal.
            float shortfall = 0f;
            string firstMiss = null;

            if (m.NormalizedDepth < rules.MinDepth)
            {
                shortfall += (rules.MinDepth - m.NormalizedDepth) * rules.DepthWeight;
                firstMiss = firstMiss ?? $"depth {m.NormalizedDepth:0.00} < {rules.MinDepth:0.00}";
            }

            if (m.PathDistance < rules.MinPathDistance && m.HorizontalDistance < rules.MinHorizontalDistance)
            {
                shortfall += (rules.MinPathDistance - m.PathDistance)
                             + (rules.MinHorizontalDistance - m.HorizontalDistance) * rules.HorizontalWeight;
                firstMiss = firstMiss ?? $"too close to entrances path={m.PathDistance:0.0}, horizontal={m.HorizontalDistance:0.0}";
            }

            if (m.DoorwayCount < rules.MinDoorways)
            {
                shortfall += (rules.MinDoorways - m.DoorwayCount) * rules.LowDoorwayBonus;
                firstMiss = firstMiss ?? $"doorways {m.DoorwayCount} < {rules.MinDoorways}";
            }

            if (m.DoorwayCount > rules.MaxDoorways)
            {
                shortfall += (m.DoorwayCount - rules.MaxDoorways) * rules.ExtraDoorwayPenalty;
                firstMiss = firstMiss ?? $"doorways {m.DoorwayCount} > {rules.MaxDoorways}";
            }

            if (profile == InteriorSelectionProfile.ShadowRaid && m.IsOnMainPath)
            {
                if (m.NormalizedBranchDepth < rules.MinBranchDepth)
                {
                    shortfall += (rules.MinBranchDepth - m.NormalizedBranchDepth) * rules.BranchWeight;
                    firstMiss = firstMiss ?? $"main-path transit room branch={m.NormalizedBranchDepth:0.00} < {rules.MinBranchDepth:0.00}";
                }

                if (m.NormalizedBranchDepth < rules.AbsoluteMinBranchDepth)
                {
                    shortfall += (rules.AbsoluteMinBranchDepth - m.NormalizedBranchDepth) * rules.BranchWeight;
                    firstMiss = firstMiss ?? $"insufficient leaf feel branch={m.NormalizedBranchDepth:0.00}";
                }
            }

            bool room = m.RoomVerdict.IsRoom;
            bool passed = firstMiss == null;
            InteriorCandidateTier tier;
            if (room)
                tier = passed ? InteriorCandidateTier.RoomStrict : InteriorCandidateTier.RoomRelaxed;
            else
                tier = passed ? InteriorCandidateTier.TransitStrict : InteriorCandidateTier.TransitRelaxed;

            string kind = room ? "room" : $"not a room ({m.RoomVerdict})";
            string reason = passed
                ? $"{kind}; gates passed ({(m.IsOnMainPath ? "main path" : "branch/leaf")})"
                : $"{kind}; {firstMiss} (shortfall {shortfall:0.0})";
            return new InteriorCandidateVerdict(tier, score, shortfall, reason);
        }

        /// <summary>
        /// Ranking: tier first, then rank score, then the tie-breakers the old selection used
        /// (depth, branch depth, area, ordinal name). Returns negative when <paramref name="a"/>
        /// should be picked over <paramref name="b"/>.
        /// </summary>
        internal static int Compare(
            in InteriorCandidateVerdict a, in InteriorCandidateMetrics am, string aName,
            in InteriorCandidateVerdict b, in InteriorCandidateMetrics bm, string bName)
        {
            int byTier = a.Tier.CompareTo(b.Tier);
            if (byTier != 0)
                return byTier;

            int byScore = b.RankScore.CompareTo(a.RankScore);
            if (byScore != 0)
                return byScore;

            int byDepth = bm.NormalizedDepth.CompareTo(am.NormalizedDepth);
            if (byDepth != 0)
                return byDepth;

            int byBranch = bm.NormalizedBranchDepth.CompareTo(am.NormalizedBranchDepth);
            if (byBranch != 0)
                return byBranch;

            int byArea = bm.Area.CompareTo(am.Area);
            if (byArea != 0)
                return byArea;

            return string.CompareOrdinal(aName ?? string.Empty, bName ?? string.Empty);
        }
    }
}
