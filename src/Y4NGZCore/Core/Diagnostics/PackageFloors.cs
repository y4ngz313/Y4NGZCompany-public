using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Logging;
using Y4NGZCore.Lifecycle;

namespace Y4NGZCore.Diagnostics
{
    /// <summary>
    /// The oldest build of each Y4NGZ package this Core serves. An older build calls Core code this
    /// Core no longer has, so its features fail. Core only reports it, in one Error per game start
    /// (<see cref="ReportOlder"/>); it disables, unpatches and shows nothing.
    /// </summary>
    internal static class PackageFloors
    {
        internal sealed class Floor
        {
            internal Floor(string guid, string displayName, string assemblyName, Version minimum)
            {
                Guid = guid;
                DisplayName = displayName;
                AssemblyName = assemblyName;
                Minimum = minimum;
            }

            internal string Guid { get; }
            internal string DisplayName { get; }
            internal string AssemblyName { get; }
            internal Version Minimum { get; }
        }

        internal static readonly Floor[] Table =
        {
            new Floor(ModuleHarmonyIds.Contracted, "Contracted", "Y4NGZCompany", new Version(1, 0, 3)),
            new Floor(ModuleHarmonyIds.ShipSystems, "Ship Systems", "Y4NGZShipSystems", new Version(1, 0, 1)),
            new Floor(ModuleHarmonyIds.MonitorTakeover, "Monitor Takeover", "Y4NGZMonitorTakeover", new Version(1, 1, 1)),
        };

        /// <summary>
        /// Writes one Error through <paramref name="log"/> naming every package of
        /// <paramref name="floors"/> installed below its minimum, and returns it; returns null and
        /// writes nothing when each is absent, equal or newer. The installed version is
        /// <paramref name="pluginVersion"/>'s answer for the GUID or, when BepInEx dropped the plugin
        /// because its type failed to load, <paramref name="loadedAssemblyVersion"/>'s for the
        /// assembly name; null from both means absent.
        /// </summary>
        internal static string ReportOlder(
            ManualLogSource log,
            IEnumerable<Floor> floors,
            Func<string, Version> pluginVersion,
            Func<string, Version> loadedAssemblyVersion,
            string coreVersion)
        {
            List<string> older = null;
            foreach (Floor floor in floors)
            {
                Version installed = pluginVersion(floor.Guid) ?? loadedAssemblyVersion(floor.AssemblyName);
                if (installed == null || !IsBelow(installed, floor.Minimum))
                    continue;

                (older ??= new List<string>()).Add(
                    $"{floor.DisplayName} {LoadReceiptText.FormatVersion(installed)} (needs {LoadReceiptText.FormatVersion(floor.Minimum)} or newer)");
            }

            if (older == null)
                return null;

            string error = $"[Y4NGZCore.Versions] Y4NGZ packages older than this Core supports are installed: {string.Join(", ", older)}; "
                + $"their features fail because they call Core code Y4NGZCore {coreVersion} no longer has; update each package named here.";
            log.LogError(error);
            return error;
        }

        /// <summary>
        /// True when <paramref name="installed"/> is below <paramref name="minimum"/> by
        /// Major.Minor.Build. The fourth part is ignored, so an assembly's 1.0.3.0 equals a plugin's 1.0.3.
        /// </summary>
        internal static bool IsBelow(Version installed, Version minimum)
        {
            if (installed.Major != minimum.Major)
                return installed.Major < minimum.Major;
            if (installed.Minor != minimum.Minor)
                return installed.Minor < minimum.Minor;
            return Math.Max(installed.Build, 0) < Math.Max(minimum.Build, 0);
        }

        /// <summary>The version of the loaded assembly named <paramref name="simpleName"/>, or null when none is loaded.</summary>
        internal static Version LoadedAssemblyVersion(string simpleName)
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                AssemblyName name;
                try
                {
                    name = assembly.GetName();
                }
                catch (Exception)
                {
                    // An assembly whose name cannot be read is not one of the packages this looks for.
                    continue;
                }

                if (string.Equals(name.Name, simpleName, StringComparison.Ordinal))
                    return name.Version;
            }

            return null;
        }
    }
}
