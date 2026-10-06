using System;
using System.Collections.Generic;

namespace Y4NGZCompany.Core.Compat
{
    /// <summary>
    /// Unity-free description of one GeneralImprovements API monitor. Keeping
    /// the row decision pure lets the 9-screen and 14-screen layouts stay under
    /// regression coverage without loading either plugin or a game scene.
    /// </summary>
    internal readonly struct GeneralImprovementsMonitorDescriptor
    {
        internal GeneralImprovementsMonitorDescriptor(
            int index,
            string name,
            float centerX,
            float centerY,
            float minX,
            float maxX)
        {
            Index = index;
            Name = name ?? string.Empty;
            CenterX = centerX;
            CenterY = centerY;
            MinX = Math.Min(minX, maxX);
            MaxX = Math.Max(minX, maxX);
        }

        internal int Index { get; }
        internal string Name { get; }
        internal float CenterX { get; }
        internal float CenterY { get; }
        internal float MinX { get; }
        internal float MaxX { get; }
    }

    internal static class GeneralImprovementsMonitorTopology
    {
        /// <summary>
        /// Chooses the upper small-screen row in left-to-right order. GI 1.5.5
        /// calls those meshes Screen1..Screen6 (extras on) or Screen3..Screen6
        /// (extras off). Geometry is the fallback for future layouts that keep
        /// the public API but rename the meshes.
        /// </summary>
        internal static int[] SelectRibbonRow(
            IReadOnlyList<GeneralImprovementsMonitorDescriptor> monitors)
        {
            if (monitors == null || monitors.Count == 0)
                return Array.Empty<int>();

            var upperNamed = new List<GeneralImprovementsMonitorDescriptor>();
            var lowerNamed = new List<GeneralImprovementsMonitorDescriptor>();
            var small = new List<GeneralImprovementsMonitorDescriptor>();

            for (int i = 0; i < monitors.Count; i++)
            {
                GeneralImprovementsMonitorDescriptor monitor = monitors[i];
                if (TryReadSmallScreenNumber(monitor.Name, out int number))
                {
                    small.Add(monitor);
                    if (number <= 6) upperNamed.Add(monitor);
                    else lowerNamed.Add(monitor);
                    continue;
                }

                if (!LooksLikeLargeScreen(monitor.Name))
                    small.Add(monitor);
            }

            List<GeneralImprovementsMonitorDescriptor> selected;
            if (upperNamed.Count >= 2)
                selected = upperNamed;
            else if (lowerNamed.Count >= 2)
                selected = lowerNamed;
            else
                selected = SelectUpperGeometryRow(small.Count > 0 ? small : Copy(monitors));

            selected.Sort((left, right) =>
            {
                int byX = left.CenterX.CompareTo(right.CenterX);
                return byX != 0 ? byX : left.Index.CompareTo(right.Index);
            });

            int[] indices = new int[selected.Count];
            for (int i = 0; i < selected.Count; i++)
                indices[i] = selected[i].Index;
            return indices;
        }

        internal static bool LooksLikeLargeScreen(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            return name.IndexOf("LScreen", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("RScreen", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("BigLeft", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("BigRight", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("BigMiddle", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("MScreen", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static List<GeneralImprovementsMonitorDescriptor> SelectUpperGeometryRow(
            List<GeneralImprovementsMonitorDescriptor> candidates)
        {
            if (candidates.Count < 3)
                return candidates;

            candidates.Sort((left, right) =>
            {
                int byY = right.CenterY.CompareTo(left.CenterY);
                return byY != 0 ? byY : left.CenterX.CompareTo(right.CenterX);
            });

            int split = -1;
            float largestGap = 0.001f;
            for (int i = 0; i < candidates.Count - 1; i++)
            {
                float gap = candidates[i].CenterY - candidates[i + 1].CenterY;
                if (gap > largestGap)
                {
                    largestGap = gap;
                    split = i + 1;
                }
            }

            if (split < 2 || candidates.Count - split < 2)
                return candidates;
            return candidates.GetRange(0, split);
        }

        private static bool TryReadSmallScreenNumber(string name, out int number)
        {
            number = 0;
            if (string.IsNullOrEmpty(name)) return false;

            int marker = name.LastIndexOf("Screen", StringComparison.OrdinalIgnoreCase);
            if (marker < 0) return false;
            int firstDigit = marker + "Screen".Length;
            if (firstDigit >= name.Length || !char.IsDigit(name[firstDigit])) return false;

            int value = 0;
            for (int i = firstDigit; i < name.Length && char.IsDigit(name[i]); i++)
                value = checked(value * 10 + (name[i] - '0'));
            if (value < 1 || value > 12) return false;
            number = value;
            return true;
        }

        private static List<GeneralImprovementsMonitorDescriptor> Copy(
            IReadOnlyList<GeneralImprovementsMonitorDescriptor> source)
        {
            var copy = new List<GeneralImprovementsMonitorDescriptor>(source.Count);
            for (int i = 0; i < source.Count; i++) copy.Add(source[i]);
            return copy;
        }
    }
}
