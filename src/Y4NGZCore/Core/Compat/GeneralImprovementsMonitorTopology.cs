using System;

namespace Y4NGZCompany.Core.Compat
{
    /// <summary>
    /// One GeneralImprovements API monitor, named by its path under GI's monitor group.
    /// </summary>
    internal readonly struct GeneralImprovementsMonitorDescriptor
    {
        internal GeneralImprovementsMonitorDescriptor(string name)
        {
            Name = name ?? string.Empty;
        }

        internal string Name { get; }
    }

    internal static class GeneralImprovementsMonitorTopology
    {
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
    }
}
