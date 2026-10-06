using System;
using System.Collections.Generic;

namespace Y4NGZCompany.ShipSystems.MonitorRow
{
    internal readonly struct MonitorFaceAnchorProjection
    {
        internal MonitorFaceAnchorProjection(float right, float up)
        {
            Right = right;
            Up = up;
        }

        internal float Right { get; }
        internal float Up { get; }
    }

    internal readonly struct MonitorFaceProjection
    {
        internal MonitorFaceProjection(
            int sourceIndex,
            int sourceOrder,
            int triangleCount,
            float minRight,
            float maxRight,
            float minUp,
            float maxUp)
        {
            SourceIndex = sourceIndex;
            SourceOrder = sourceOrder;
            TriangleCount = triangleCount;
            MinRight = minRight;
            MaxRight = maxRight;
            MinUp = minUp;
            MaxUp = maxUp;
        }

        internal int SourceIndex { get; }
        internal int SourceOrder { get; }
        internal int TriangleCount { get; }
        internal float MinRight { get; }
        internal float MaxRight { get; }
        internal float MinUp { get; }
        internal float MaxUp { get; }
        internal float Width => MaxRight - MinRight;
        internal float Height => MaxUp - MinUp;
        internal float CenterRight => (MinRight + MaxRight) * 0.5f;
        internal float CenterUp => (MinUp + MaxUp) * 0.5f;
    }

    internal static class MonitorWallFaceSelectionMath
    {
        internal const int MinimumPhysicalFaceCount = 6;
        private const int ExpectedFacesPerRow = 3;
        private const float MinimumSpan = 0.0001f;
        private const float MinimumCenterTolerance = 0.02f;
        private const float DuplicateCenterToleranceScale = 0.2f;
        private const float MinimumDuplicateOverlapRatio = 0.75f;
        private const float AnchorToleranceScale = 0.1f;
        private const float RowToleranceScale = 0.3f;
        private const float MinimumColumnOverlapRatio = 0.7f;
        private const float MinimumPartnerSizeRatio = 0.7f;
        private const float MinimumRowSeparationScale = 0.65f;

        // Real BlackScreen faces are near-identical small monitors. A stray
        // large component that otherwise passes anchor/column matching is
        // rejected here so a giant overlay can never be built from it. Ratios
        // tolerate legitimate UV noise while still catching incompatible sizes.
        private const float SizeSanityMaxRatio = 1.75f;
        private const float SizeSanityMinRatio = 0.4f;

        // FindAnchorMatches previously scaled its tolerance off each
        // candidate's own width/height, which let an oversized stray
        // component self-supply a tolerance large enough to win anchor
        // matching. Capping the tolerance at a multiple of the group's
        // median component size prevents that self-inflation while still
        // giving legitimate small-monitor noise room to match.
        private const float AnchorToleranceSizeCapScale = 1.5f;

        internal static bool TrySelectCanonical(
            IReadOnlyList<MonitorFaceProjection> source,
            MonitorFaceAnchorProjection profitAnchor,
            MonitorFaceAnchorProjection deadlineAnchor,
            out int[] selectedSourceIndices,
            out int ignoredProjectionDuplicates,
            out int[] rejectedSourceIndices,
            out string detail)
        {
            selectedSourceIndices = Array.Empty<int>();
            rejectedSourceIndices = Array.Empty<int>();
            ignoredProjectionDuplicates = 0;
            detail = "fewer than six projected BlackScreen components";
            if (source == null || source.Count < MinimumPhysicalFaceCount)
                return false;

            List<int> canonical = CollapseProjectionDuplicates(
                source,
                out ignoredProjectionDuplicates);
            if (canonical.Count < MinimumPhysicalFaceCount)
            {
                detail = $"only {canonical.Count} distinct projections remained after duplicate collapse";
                return false;
            }

            float medianCandidateWidth = MedianSpan(source, canonical, useHeight: false);
            float medianCandidateHeight = MedianSpan(source, canonical, useHeight: true);
            float anchorWidthCap = medianCandidateWidth * AnchorToleranceSizeCapScale;
            float anchorHeightCap = medianCandidateHeight * AnchorToleranceSizeCapScale;
            List<int> profitMatches = FindAnchorMatches(
                source, canonical, profitAnchor, anchorWidthCap, anchorHeightCap);
            List<int> deadlineMatches = FindAnchorMatches(
                source, canonical, deadlineAnchor, anchorWidthCap, anchorHeightCap);
            if (profitMatches.Count != 1)
            {
                detail = $"profit anchor matched {profitMatches.Count} components " +
                    FormatSourceIndices(source, profitMatches);
                return false;
            }
            if (deadlineMatches.Count != 1)
            {
                detail = $"deadline anchor matched {deadlineMatches.Count} components " +
                    FormatSourceIndices(source, deadlineMatches);
                return false;
            }

            int profitFace = profitMatches[0];
            int deadlineFace = deadlineMatches[0];
            if (profitFace == deadlineFace)
            {
                detail = $"profit and deadline anchors both matched component {source[profitFace].SourceIndex}";
                return false;
            }

            float medianHeight = MedianSpan(source, canonical, useHeight: true);
            float rowTolerance = Math.Max(
                MinimumCenterTolerance,
                medianHeight * RowToleranceScale);
            float referenceCenterUp =
                (source[profitFace].CenterUp + source[deadlineFace].CenterUp) * 0.5f;

            var referenceRow = new List<int>(ExpectedFacesPerRow);
            for (int i = 0; i < canonical.Count; i++)
            {
                int candidate = canonical[i];
                if (Math.Abs(source[candidate].CenterUp - referenceCenterUp) <= rowTolerance)
                    referenceRow.Add(candidate);
            }
            if (referenceRow.Count != ExpectedFacesPerRow)
            {
                detail = $"anchor reference row contained {referenceRow.Count} components " +
                    $"{FormatSourceIndices(source, referenceRow)}; expected three";
                return false;
            }

            var partners = new List<int>(ExpectedFacesPerRow);
            float minimumRowSeparation = medianHeight * MinimumRowSeparationScale;
            for (int referenceIndex = 0; referenceIndex < referenceRow.Count; referenceIndex++)
            {
                int reference = referenceRow[referenceIndex];
                var matches = new List<int>();
                for (int candidateIndex = 0; candidateIndex < canonical.Count; candidateIndex++)
                {
                    int candidate = canonical[candidateIndex];
                    if (referenceRow.Contains(candidate))
                        continue;
                    if (Math.Abs(source[candidate].CenterUp - referenceCenterUp) <
                        minimumRowSeparation)
                    {
                        continue;
                    }
                    if (AreColumnPartners(source[reference], source[candidate]))
                        matches.Add(candidate);
                }

                if (matches.Count != 1)
                {
                    detail = $"reference component {source[reference].SourceIndex} matched " +
                        $"{matches.Count} vertical partners {FormatSourceIndices(source, matches)}";
                    return false;
                }
                if (partners.Contains(matches[0]))
                {
                    detail = $"component {source[matches[0]].SourceIndex} matched more than one reference column";
                    return false;
                }
                partners.Add(matches[0]);
            }

            float partnerCenterUp = AverageCenterUp(source, partners);
            int rowDirection = Math.Sign(partnerCenterUp - referenceCenterUp);
            if (rowDirection == 0)
            {
                detail = "paired row did not separate from the anchor reference row";
                return false;
            }
            for (int i = 0; i < partners.Count; i++)
            {
                MonitorFaceProjection partner = source[partners[i]];
                if (Math.Sign(partner.CenterUp - referenceCenterUp) != rowDirection ||
                    Math.Abs(partner.CenterUp - partnerCenterUp) > rowTolerance)
                {
                    detail = $"vertical partners did not form one three-face row " +
                        FormatSourceIndices(source, partners);
                    return false;
                }
            }

            // The anchored quota/deadline row has three faces, but the live
            // partner/ticker row has a fourth same-sized face between two of
            // those columns. Retain compatible faces that are aligned with
            // the partner row and fall inside its established horizontal
            // span; components outside that boundary remain rejected.
            float partnerMedianWidth = MedianSpan(source, partners, useHeight: false);
            float partnerMedianHeight = MedianSpan(source, partners, useHeight: true);
            float minimumPartnerCenterRight = float.PositiveInfinity;
            float maximumPartnerCenterRight = float.NegativeInfinity;
            for (int i = 0; i < partners.Count; i++)
            {
                minimumPartnerCenterRight = Math.Min(
                    minimumPartnerCenterRight,
                    source[partners[i]].CenterRight);
                maximumPartnerCenterRight = Math.Max(
                    maximumPartnerCenterRight,
                    source[partners[i]].CenterRight);
            }

            var partnerRow = new List<int>(partners);
            for (int i = 0; i < canonical.Count; i++)
            {
                int candidate = canonical[i];
                if (referenceRow.Contains(candidate) || partnerRow.Contains(candidate))
                    continue;
                MonitorFaceProjection face = source[candidate];
                float width = Math.Max(MinimumSpan, face.Width);
                float height = Math.Max(MinimumSpan, face.Height);
                bool compatibleSize =
                    width <= partnerMedianWidth * SizeSanityMaxRatio &&
                    width >= partnerMedianWidth * SizeSanityMinRatio &&
                    height <= partnerMedianHeight * SizeSanityMaxRatio &&
                    height >= partnerMedianHeight * SizeSanityMinRatio;
                if (compatibleSize &&
                    Math.Abs(face.CenterUp - partnerCenterUp) <= rowTolerance &&
                    face.CenterRight >= minimumPartnerCenterRight &&
                    face.CenterRight <= maximumPartnerCenterRight)
                {
                    partnerRow.Add(candidate);
                }
            }

            var selected = new List<int>(canonical.Count);
            selected.AddRange(referenceRow);
            selected.AddRange(partnerRow);
            var rejected = new List<int>();
            for (int i = 0; i < canonical.Count; i++)
            {
                if (!selected.Contains(canonical[i]))
                    rejected.Add(canonical[i]);
            }

            float selectedMedianWidth = MedianSpan(source, selected, useHeight: false);
            float selectedMedianHeight = MedianSpan(source, selected, useHeight: true);
            for (int i = 0; i < selected.Count; i++)
            {
                MonitorFaceProjection face = source[selected[i]];
                float width = Math.Max(MinimumSpan, face.Width);
                float height = Math.Max(MinimumSpan, face.Height);
                bool widthOutOfRange = width > selectedMedianWidth * SizeSanityMaxRatio ||
                    width < selectedMedianWidth * SizeSanityMinRatio;
                bool heightOutOfRange = height > selectedMedianHeight * SizeSanityMaxRatio ||
                    height < selectedMedianHeight * SizeSanityMinRatio;
                if (!widthOutOfRange && !heightOutOfRange)
                    continue;

                selectedSourceIndices = Array.Empty<int>();
                rejectedSourceIndices = Array.Empty<int>();
                detail = $"component {face.SourceIndex} failed size-sanity " +
                    $"(width={width:0.000}, height={height:0.000}, " +
                    $"medianWidth={selectedMedianWidth:0.000}, medianHeight={selectedMedianHeight:0.000}); " +
                    $"selected sizes: {FormatSelectedSizes(source, selected)}";
                return false;
            }

            selectedSourceIndices = ToSourceIndices(source, selected);
            rejectedSourceIndices = ToSourceIndices(source, rejected);
            detail = $"anchors profit={source[profitFace].SourceIndex}, " +
                $"deadline={source[deadlineFace].SourceIndex}; " +
                $"reference={FormatSourceIndices(source, referenceRow)}, " +
                $"partnerRow={FormatSourceIndices(source, partnerRow)}, " +
                $"unpaired={FormatSourceIndices(source, rejected)}";
            return true;
        }

        private static List<int> CollapseProjectionDuplicates(
            IReadOnlyList<MonitorFaceProjection> source,
            out int ignoredProjectionDuplicates)
        {
            ignoredProjectionDuplicates = 0;
            var ordered = new List<int>(source.Count);
            for (int i = 0; i < source.Count; i++)
                ordered.Add(i);
            ordered.Sort((left, right) =>
            {
                int sourceOrder = source[left].SourceOrder.CompareTo(source[right].SourceOrder);
                return sourceOrder != 0
                    ? sourceOrder
                    : source[left].SourceIndex.CompareTo(source[right].SourceIndex);
            });

            var canonical = new List<int>(source.Count);
            for (int orderIndex = 0; orderIndex < ordered.Count; orderIndex++)
            {
                int candidate = ordered[orderIndex];
                bool duplicate = false;
                for (int selectedIndex = 0; selectedIndex < canonical.Count; selectedIndex++)
                {
                    if (!AreProjectionDuplicates(source[candidate], source[canonical[selectedIndex]]))
                        continue;
                    duplicate = true;
                    ignoredProjectionDuplicates++;
                    break;
                }
                if (!duplicate)
                    canonical.Add(candidate);
            }
            return canonical;
        }

        private static List<int> FindAnchorMatches(
            IReadOnlyList<MonitorFaceProjection> source,
            IReadOnlyList<int> canonical,
            MonitorFaceAnchorProjection anchor,
            float anchorWidthCap,
            float anchorHeightCap)
        {
            var matches = new List<int>();
            for (int i = 0; i < canonical.Count; i++)
            {
                int candidate = canonical[i];
                MonitorFaceProjection face = source[candidate];
                float cappedWidth = Math.Min(Math.Max(MinimumSpan, face.Width), anchorWidthCap);
                float cappedHeight = Math.Min(Math.Max(MinimumSpan, face.Height), anchorHeightCap);
                float tolerance = Math.Max(
                    MinimumCenterTolerance,
                    Math.Min(cappedWidth, cappedHeight) * AnchorToleranceScale);
                if (anchor.Right >= face.MinRight - tolerance &&
                    anchor.Right <= face.MaxRight + tolerance &&
                    anchor.Up >= face.MinUp - tolerance &&
                    anchor.Up <= face.MaxUp + tolerance)
                {
                    matches.Add(candidate);
                }
            }
            return matches;
        }

        private static bool AreColumnPartners(
            MonitorFaceProjection reference,
            MonitorFaceProjection candidate)
        {
            float referenceWidth = Math.Max(MinimumSpan, reference.Width);
            float candidateWidth = Math.Max(MinimumSpan, candidate.Width);
            float referenceHeight = Math.Max(MinimumSpan, reference.Height);
            float candidateHeight = Math.Max(MinimumSpan, candidate.Height);
            float sharedWidth = Math.Max(
                0f,
                Math.Min(reference.MaxRight, candidate.MaxRight) -
                Math.Max(reference.MinRight, candidate.MinRight));
            float widthRatio =
                Math.Min(referenceWidth, candidateWidth) /
                Math.Max(referenceWidth, candidateWidth);
            float heightRatio =
                Math.Min(referenceHeight, candidateHeight) /
                Math.Max(referenceHeight, candidateHeight);
            return sharedWidth >=
                    Math.Min(referenceWidth, candidateWidth) * MinimumColumnOverlapRatio &&
                widthRatio >= MinimumPartnerSizeRatio &&
                heightRatio >= MinimumPartnerSizeRatio;
        }

        private static bool AreProjectionDuplicates(
            MonitorFaceProjection left,
            MonitorFaceProjection right)
        {
            float leftWidth = Math.Max(MinimumSpan, left.Width);
            float rightWidth = Math.Max(MinimumSpan, right.Width);
            float leftHeight = Math.Max(MinimumSpan, left.Height);
            float rightHeight = Math.Max(MinimumSpan, right.Height);
            float sharedWidth = Math.Max(
                0f,
                Math.Min(left.MaxRight, right.MaxRight) -
                Math.Max(left.MinRight, right.MinRight));
            float sharedHeight = Math.Max(
                0f,
                Math.Min(left.MaxUp, right.MaxUp) -
                Math.Max(left.MinUp, right.MinUp));
            float minimumWidth = Math.Min(leftWidth, rightWidth);
            float minimumHeight = Math.Min(leftHeight, rightHeight);
            float rightTolerance = Math.Max(
                MinimumCenterTolerance,
                minimumWidth * DuplicateCenterToleranceScale);
            float upTolerance = Math.Max(
                MinimumCenterTolerance,
                minimumHeight * DuplicateCenterToleranceScale);

            return Math.Abs(left.CenterRight - right.CenterRight) <= rightTolerance &&
                Math.Abs(left.CenterUp - right.CenterUp) <= upTolerance &&
                sharedWidth >= minimumWidth * MinimumDuplicateOverlapRatio &&
                sharedHeight >= minimumHeight * MinimumDuplicateOverlapRatio;
        }

        private static float MedianSpan(
            IReadOnlyList<MonitorFaceProjection> source,
            IReadOnlyList<int> indices,
            bool useHeight)
        {
            var spans = new List<float>(indices.Count);
            for (int i = 0; i < indices.Count; i++)
            {
                MonitorFaceProjection face = source[indices[i]];
                spans.Add(Math.Max(MinimumSpan, useHeight ? face.Height : face.Width));
            }
            spans.Sort();
            int middle = spans.Count / 2;
            return (spans.Count & 1) == 0
                ? (spans[middle - 1] + spans[middle]) * 0.5f
                : spans[middle];
        }

        private static float AverageCenterUp(
            IReadOnlyList<MonitorFaceProjection> source,
            IReadOnlyList<int> indices)
        {
            float total = 0f;
            for (int i = 0; i < indices.Count; i++)
                total += source[indices[i]].CenterUp;
            return indices.Count > 0 ? total / indices.Count : 0f;
        }

        private static int[] ToSourceIndices(
            IReadOnlyList<MonitorFaceProjection> source,
            IReadOnlyList<int> indices)
        {
            var result = new int[indices.Count];
            for (int i = 0; i < indices.Count; i++)
                result[i] = source[indices[i]].SourceIndex;
            return result;
        }

        private static string FormatSelectedSizes(
            IReadOnlyList<MonitorFaceProjection> source,
            IReadOnlyList<int> indices)
        {
            var values = new string[indices.Count];
            for (int i = 0; i < indices.Count; i++)
            {
                MonitorFaceProjection face = source[indices[i]];
                values[i] = $"#{face.SourceIndex}(w={face.Width:0.000},h={face.Height:0.000})";
            }
            return "[" + string.Join(",", values) + "]";
        }

        private static string FormatSourceIndices(
            IReadOnlyList<MonitorFaceProjection> source,
            IReadOnlyList<int> indices)
        {
            if (indices == null || indices.Count == 0)
                return "[]";
            var values = new string[indices.Count];
            for (int i = 0; i < indices.Count; i++)
                values[i] = source[indices[i]].SourceIndex.ToString();
            return "[" + string.Join(",", values) + "]";
        }
    }
}
